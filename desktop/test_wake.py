"""Isolated Windows tests. The fake server never opens a Codex connection."""
from argparse import Namespace
from contextlib import contextmanager
import os
from pathlib import Path
import sys
import tempfile
import unittest
from unittest.mock import Mock, patch
import uuid

import bridge
import wake

TEST_THREAD = "00000000-0000-4000-8000-000000000001"


def submit(folder, rev):
    return bridge.send(Namespace(root=folder.parent, parent=folder.name, revision=rev, manual=False,
                                 edition="模拟回稿", images=[folder / "01.png"], project=None))


class Fake:
    def __init__(self, folder, rev):
        self.folder, self.rev = folder, rev
        self.thread = dict(id=TEST_THREAD, cwd=bridge.read(folder / "origin.json")["cwd"],
                           status=dict(type="idle"))
        self.starts = 0
        self.disconnect = False

    @contextmanager
    def connect(self):
        yield self, Mock()

    def call(self, method, **params):
        assert params["threadId"] == TEST_THREAD
        if method == "thread/turns/list":
            return dict(data=[])
        if method in ("thread/read", "thread/resume"):
            return dict(thread=self.thread)
        assert method == "turn/start"
        message = params["input"][0]["text"]
        assert f"receive {self.folder.name} --revision {self.rev}" in message
        assert f"send --parent {self.folder.name} --revision {self.rev}" in message
        assert params["sandboxPolicy"]["type"] == "workspaceWrite"
        self.starts += 1
        if self.disconnect:
            raise ConnectionError()
        result = bridge.receive(Namespace(root=self.folder.parent, id=self.folder.name,
                                          revision=self.rev, seconds=0))
        assert result["status"] == "received"
        submit(self.folder, self.rev)
        return dict(turn=dict(id="test-turn"))

    def events(self):
        for tid in ("unrelated", TEST_THREAD):
            yield dict(method="turn/completed", params=dict(threadId=tid, turn=dict(
                id="test-turn", status="completed" if tid == TEST_THREAD else "failed")))


def simulate(folder, rev, thread, fake=None):
    assert thread == TEST_THREAD
    server = fake or Fake(folder, rev)
    with patch.object(wake, "connect", server.connect), patch.dict(os.environ, CODEX_THREAD_ID=thread):
        wake.run(folder, rev, thread)


class Tests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        root = Path(tmp.name)
        image = root / "example.png"
        image.write_bytes(b"Preview")
        env = patch.dict(os.environ, CODEX_THREAD_ID=TEST_THREAD)
        env.start()
        self.addCleanup(env.stop)
        request = bridge.send(Namespace(root=root, project="test", edition="first", manual=False,
                                        images=[image], parent=None, revision=None))
        self.folder = root / request["id"]
        self.rev = uuid.uuid4().hex
        self.server = Fake(self.folder, self.rev)
        preview = bridge.read(self.folder / "request.json")["variants"][0]
        reply = dict(id=request["id"], revision=self.rev, choices=[
            dict(hash=preview["hash"], decision="keep", marks=[])])
        for file in ("draft.json", "reply.json"):
            bridge.write(self.folder / file, reply)

    def dispatch(self):
        simulate(self.folder, self.rev, TEST_THREAD, self.server)
        return bridge.read(self.folder / f"wake-{self.rev}.json")["state"]

    def test_once_and_return(self):
        self.assertEqual(self.dispatch(), "done")
        self.dispatch()
        self.assertEqual(self.server.starts, 1)
        result = submit(self.folder, self.rev)
        self.assertEqual(result["status"], "already_sent")
        child = self.folder.parent / result["id"]
        self.assertEqual(bridge.origin_for(child)["thread"], TEST_THREAD)
        self.assertEqual(bridge.read(child / "request.json")["parentRevision"], self.rev)

    def test_wrong_thread_then_retry(self):
        self.server.thread["id"] = "other"
        self.assertEqual(self.dispatch(), "failed")
        self.assertEqual(self.server.starts, 0)
        self.server.thread["id"] = TEST_THREAD
        self.assertEqual(self.dispatch(), "done")

    def test_no_replay_on_disconnect(self):
        self.server.disconnect = True
        self.assertEqual(self.dispatch(), "unknown")
        self.dispatch()
        self.assertEqual(self.server.starts, 1)

    def test_desktop_owner_gets_one_queued_request(self):
        original = self.server.call
        queued = []

        def call(method, **params):
            if method == "thread/resume":
                raise wake.ActiveWriter(method)
            if method == "thread/queue/add":
                queued.append(params["threadId"])
                bridge.write(self.folder / "received.json", dict(revision=self.rev))
                return dict(queuedSubmission=dict(id="submission", clientUserMessageId=params["clientUserMessageId"]))
            return original(method, **params)

        self.server.call = call
        self.assertEqual(self.dispatch(), "read")
        self.dispatch()
        self.assertEqual(queued, [TEST_THREAD])
        self.assertEqual(self.server.starts, 0)

    def test_unrelated_resume_failure_is_not_queued(self):
        original = self.server.call
        methods = []

        def call(method, **params):
            methods.append(method)
            if method == "thread/resume":
                raise RuntimeError(method)
            return original(method, **params)

        self.server.call = call
        self.assertEqual(self.dispatch(), "failed")
        self.assertEqual(methods, ["thread/read", "thread/resume"])

    def test_edited(self):
        bridge.write(self.folder / "draft.json", dict(revision=uuid.uuid4().hex))
        self.assertEqual(self.dispatch(), "failed")
        self.assertEqual(self.server.starts, 0)
        with self.assertRaises(ValueError):
            submit(self.folder, self.rev)

    def test_consumed(self):
        bridge.write(self.folder / "received.json", dict(revision=self.rev))
        self.assertEqual(self.dispatch(), "read")
        self.assertEqual(self.server.starts, 0)

    def test_changed_request(self):
        bridge.write(self.folder / "request.json", {})
        self.assertEqual(self.dispatch(), "failed")
        self.assertEqual(self.server.starts, 0)

    def test_cross_thread(self):
        with patch.dict(os.environ, CODEX_THREAD_ID=str(uuid.uuid4())):
            with self.assertRaises(ValueError):
                submit(self.folder, self.rev)


if __name__ == "__main__":
    if len(sys.argv) == 4:
        simulate(Path(sys.argv[1]), sys.argv[2], sys.argv[3])
    else:
        unittest.main()
