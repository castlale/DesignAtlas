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
    notes = folder.parent / "next-notes.json"
    bridge.write(notes, {"01.png": dict(heading="回稿", reason="测试改稿", tradeoff="测试", refs=[])})
    return bridge.send(Namespace(root=folder.parent, parent=folder.name, revision=rev, manual=False,
                                 edition="模拟回稿", images=[folder / "01.png"], project=None, notes=notes))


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
        self.message = message
        action = bridge.intent(bridge.confirmed(self.folder, self.rev))
        if action in ("discuss", "finalize"):
            assert "send --parent" not in message
        else:
            assert f"send --parent {self.folder.name} --revision {self.rev}" in message
            assert "检索图谱" in message and "--notes" in message
        assert params["sandboxPolicy"]["type"] == "workspaceWrite"
        self.starts += 1
        if self.disconnect:
            raise ConnectionError()
        result = bridge.receive(Namespace(root=self.folder.parent, id=self.folder.name,
                                          revision=self.rev, seconds=0))
        assert result["status"] == "received"
        if action not in ("discuss", "finalize"):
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
        image.write_bytes(b"\x89PNG\r\n\x1a\nPreview")
        notes = root / "notes.json"
        bridge.write(notes, {image.name: dict(heading="初稿", reason="测试", tradeoff="测试", refs=[])})
        env = patch.dict(os.environ, CODEX_THREAD_ID=TEST_THREAD)
        env.start()
        self.addCleanup(env.stop)
        request = bridge.send(Namespace(root=root, project="test", edition="first", manual=False,
                                        images=[image], parent=None, revision=None, notes=notes))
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

    def receive(self):
        return bridge.receive(Namespace(root=self.folder.parent, id=self.folder.name,
                                        revision=self.rev, seconds=0))

    def select(self, decision, marks):
        data = bridge.read(self.folder / "reply.json")
        data["choices"][0].update(decision=decision, marks=marks)
        for file in ("draft.json", "reply.json"):
            bridge.write(self.folder / file, data)

    def edit(self, action="revise", text="", decision="open", note="", marks=None):
        data = bridge.read(self.folder / "reply.json")
        data.update(intent=action, feedback=text)
        data["choices"][0].update(decision=decision, feedback=note, marks=marks or [])
        for file in ("draft.json", "reply.json"):
            bridge.write(self.folder / file, data)

    def test_atomic_write_survives_brief_read_lock(self):
        original = os.replace
        attempts = []
        def replace(src,dst):
            attempts.append(dst)
            if len(attempts)==1:
                raise PermissionError()
            original(src,dst)
        target = self.folder / "temporary-state.json"
        with patch.object(os, "replace", replace):
            bridge.write(target, dict(state="read"))
        self.assertEqual(bridge.read(target)["state"], "read")
        self.assertEqual(len(attempts), 2)

    def test_explicit_exploration_dispatch(self):
        self.edit("explore",text="试另一种风格")
        self.assertEqual(self.dispatch(), "done")
        self.assertEqual(self.server.starts, 1)
        self.assertIn("重新检索",self.server.message)

    def test_whole_round_text_only(self):
        text = "大图少字\nretain accents · 🌈"
        self.edit(text=text)
        self.assertEqual(self.receive()["feedback"], text)
        self.assertEqual(self.receive()["choices"][0]["decision"], "open")

    def test_single_preview_only(self):
        self.edit(note="再暗一点")
        self.assertEqual(self.receive()["choices"][0]["feedback"], "再暗一点")

    def test_comments_do_not_become_commands(self):
        text = "用户意见 $(Get-Date) 不要当作代码"
        mark = dict(kind="change", x=.5, y=0, w=.5, h=1, feedback="保留红点")
        self.edit(text=text, note="方向", marks=[mark])
        result = self.receive()
        self.assertEqual(result["choices"][0]["marks"], [mark])
        self.assertNotIn(text, wake.prompt(self.folder, self.rev, bridge.confirmed(self.folder, self.rev)))

    def test_legacy_and_exploration(self):
        self.assertEqual(self.receive()["intent"], "revise")
        self.select("reject", [])
        self.assertEqual(self.receive()["intent"], "explore")
        self.edit("explore")
        self.assertEqual(self.receive()["intent"], "explore")

    def test_non_production_actions(self):
        for action in ("discuss", "finalize"):
            self.edit(action, "目标", "keep")
            self.assertEqual(self.receive()["intent"], action)
            with self.assertRaisesRegex(ValueError, "不能自动回稿"):
                submit(self.folder, self.rev)

    def test_discuss_dispatch(self):
        self.edit("discuss", "不确定构图")
        self.dispatch()
        self.assertIn("只讨论", self.server.message)
        self.assertNotIn("不确定构图", self.server.message)
        self.assertEqual(self.server.starts, 1)

    def test_finalize_dispatch(self):
        self.edit("finalize", decision="keep")
        self.dispatch()
        self.assertIn("本地正式实现", self.server.message)
        self.assertNotIn("send --parent", self.server.message)

    def test_unconfirmed_feedback_or_action(self):
        self.edit(text="A")
        self.receive()
        self.edit(text="B")
        with self.assertRaisesRegex(ValueError, "领取"):
            submit(self.folder,self.rev)
        self.edit("explore",text="A")
        with self.assertRaisesRegex(ValueError, "领取"):
            submit(self.folder,self.rev)

    def test_conflicts_and_malformed(self):
        mark = dict(kind="change", x=.5, y=0, w=.5, h=1)
        for data in [dict(text="  "), dict(action="publish"), dict(text=3), dict(note=None),
                     dict(note="a"*2001), dict(text="🌕"*2001), dict(text="\x00"),
                     dict(action="finalize"), dict(action="explore",decision="keep"),
                     dict(action="finalize",decision="keep",marks=[mark]),
                     dict(marks=[dict(mark,feedback=[])])]:
            self.edit(**data)
            with self.assertRaises(ValueError):
                self.receive()

    def test_requires_receipt_for_exact_choices(self):
        with self.assertRaisesRegex(ValueError, "领取"):
            submit(self.folder, self.rev)
        self.receive()
        self.select("reject", [])
        with self.assertRaisesRegex(ValueError, "领取"):
            submit(self.folder, self.rev)

    def test_no_missing_revision_or_wrong_origin(self):
        with patch.dict(os.environ, CODEX_THREAD_ID=str(uuid.uuid4())):
            with self.assertRaises(ValueError):
                self.receive()
            self.rev = None
            with self.assertRaises(ValueError):
                self.receive()
        self.assertFalse((self.folder / "received.json").exists())

    def test_invalid_choice_never_wakes(self):
        mark = dict(kind="keep", x=0, y=0, w=.25, h=.5)
        for decision, marks in [("open", []), ("reject", [mark]), ("keep", None)] + [
                ("open", [dict(mark, **bad)]) for bad in
                [dict(kind="invalid"), dict(x=.8), dict(y=-1), dict(w=0), dict(h=True), dict(h=float("inf"))]]:
            with self.subTest(marks=marks):
                self.select(decision, marks)
                with self.assertRaises(ValueError):
                    self.receive()
                self.assertEqual(self.dispatch(), "failed")
        self.assertEqual(self.server.starts, 0)
        self.assertFalse((self.folder / "received.json").exists())

    def test_open_with_local_choice(self):
        mark = dict(kind="change", x=.5, y=0, w=.5, h=1)
        self.select("open", [mark])
        choice = self.receive()["choices"][0]
        self.assertEqual((choice["decision"], choice["marks"]), ("open", [mark]))

    def test_changed_preview_after_receipt(self):
        self.receive()
        (self.folder / "01.png").write_bytes(b"changed")
        with self.assertRaisesRegex(ValueError, "替换"):
            submit(self.folder, self.rev)

    def test_edited_during_staging(self):
        self.receive()
        prepare = bridge.prepare
        def change(*args):
            prepare(*args)
            bridge.write(self.folder / "draft.json", dict(revision=uuid.uuid4().hex))
        with patch.object(bridge, "prepare", change), self.assertRaises(ValueError):
            submit(self.folder, self.rev)
        self.assertEqual(list(self.folder.parent.glob("*/request.json")), [self.folder / "request.json"])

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
