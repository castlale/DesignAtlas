"""Transport fixtures. Synthetic inbox only; never launch a Codex process."""
from contextlib import contextmanager, redirect_stdout
import io
import json
import os
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock, patch
import sys
import tempfile
import unittest
import uuid

import wake


class Clock:
    def __init__(self):
        self.seconds = 0
        self.on_sleep = lambda: None

    def monotonic(self):
        return self.seconds

    time = monotonic

    def sleep(self, seconds):
        self.seconds += seconds
        self.on_sleep()


class Session:
    def __init__(self, folder):
        self.number = folder.name
        self.thread = str(uuid.uuid4())
        self.rev = uuid.uuid4().hex
        self.origin = dict(thread=self.thread, cwd=str(folder))
        self.request = dict(source="general", question="NEVER_INCLUDE_QUESTION")
        self.reply = dict(intent="revise", feedback="NEVER_INCLUDE_FEEDBACK")
        self.state = dict(revision=self.rev, phase="submitted", channel="atlas", conflict=False)
        self.thread_record = dict(id=self.thread, cwd=str(folder), status={"type": "idle"})
        self.mode = "queue"
        self.rpc_calls = []
        self.outputs = []
        self.marker = folder / f"dispatch-{self.rev}"
        self.clock = Clock()
        self.on_send = lambda: None
        self.on_resume = lambda: None

    def status(self, root, number):
        assert number == self.number
        return self.state.copy()

    def check_delivery(self, root, number, rev, thread):
        if self.state["revision"] != rev or self.thread != thread or self.state["conflict"]:
            raise ValueError("Changed")
        return self.origin, self.request, self.reply

    def set_transport(self, root, number, rev, phase):
        if (self.state["revision"] != rev or self.state["conflict"] or
                self.state["phase"] not in ("submitted", "queued", "failed")):
            return False
        self.state["phase"] = phase
        self.outputs.append(phase)
        return True

    @contextmanager
    def connect(self):
        yield self, Mock()

    def call(self, method, **params):
        self.rpc_calls.append(method)
        assert params["threadId"] == self.thread
        if method == "thread/read":
            assert not params["includeTurns"]
            return {"thread": self.thread_record}
        if method == "thread/resume":
            self.on_resume()
            if self.mode == "direct":
                return {"thread": self.thread_record}
            raise wake.ActiveWriter(method)
        assert self.marker.exists()
        assert params["clientUserMessageId"] == str(uuid.UUID(self.rev))
        self.sent = params
        self.on_send()
        if method == "thread/queue/add":
            return dict(queuedSubmission=dict(id="entry", clientUserMessageId=str(uuid.UUID(self.rev))))
        assert method == "turn/start"
        return dict(turn=dict(id="answer"))

    def events(self):
        for thread in ("other", self.thread):
            yield dict(method="turn/completed",
                       params=dict(threadId=thread, turn=dict(id="answer", status="completed")))


class TransportTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        folder = self.root / uuid.uuid4().hex
        folder.mkdir()
        self.fake = s = Session(folder)
        self.enterContext(patch.dict(sys.modules, review=s))
        self.enterContext(patch.object(wake, "connect", s.connect))
        self.enterContext(patch.object(wake, "time", s.clock))
        self.enterContext(patch.object(wake.subprocess, "Popen", side_effect=AssertionError("live RPC")))

    def send(self):
        s = self.fake
        wake.run_v2(self.root, s.number, s.rev, s.thread)
        return s.state["phase"]

    def test_queue_receipt_and_no_replay(self):
        s = self.fake
        s.clock.on_sleep = lambda: s.state.update(phase="claimed")
        self.assertEqual(self.send(), "claimed")
        self.assertEqual(s.outputs, ["queued"])
        self.assertEqual(s.clock.seconds, 1)
        self.assertEqual(self.send(), "claimed")
        self.assertEqual(s.rpc_calls, ["thread/read", "thread/resume", "thread/queue/add"])

    def test_late_receipt_not_overridden_or_replayed(self):
        s = self.fake
        self.assertEqual(self.send(), "unknown")
        self.assertEqual(s.clock.seconds, 600)
        self.assertEqual(s.outputs, ["queued", "unknown"])
        self.assertEqual(self.send(), "unknown")
        s.clock.sleep(1)
        s.state.update(phase="claimed")
        self.assertEqual(self.send(), "claimed")
        self.assertEqual(s.rpc_calls.count("thread/queue/add"), 1)

    def test_missing_method_is_a_known_rejection(self):
        s = self.fake
        rpc = wake.Server(None)
        rpc.send = Mock()
        rpc.events = lambda: iter([dict(id=rpc.seq, error={"code": -32601})])
        s.on_send = lambda: rpc.call("thread/queue/add")
        self.assertEqual(self.send(), "failed")
        self.assertFalse(s.marker.exists())
        self.assertNotIn("turn/start", s.rpc_calls)
        s.state.update(phase="claimed")
        self.assertEqual(self.send(), "claimed")
        self.assertEqual(s.rpc_calls.count("thread/queue/add"), 1)

    def test_ambiguous_queue_error_never_retries(self):
        s = self.fake
        s.on_send = Mock(side_effect=ConnectionError("lost"))
        self.assertEqual(self.send(), "unknown")
        self.assertTrue(s.marker.exists())
        self.assertEqual(self.send(), "unknown")
        self.assertEqual(s.rpc_calls.count("thread/queue/add"), 1)

    def test_failed_preflight_can_retry_on_same_revision(self):
        s = self.fake
        s.thread_record["id"] = "other"
        self.assertEqual(self.send(), "failed")
        self.assertFalse(s.marker.exists())
        s.thread_record["id"] = s.thread
        s.clock.on_sleep = lambda: s.state.update(phase="claimed")
        self.assertEqual(self.send(), "claimed")
        self.assertEqual(s.outputs, ["failed", "submitted", "queued"])

    def test_unclaimed_completed_turn_not_an_artifact(self):
        s = self.fake
        s.mode = "direct"
        self.assertEqual(self.send(), "unknown")
        self.assertEqual(s.sent["approvalPolicy"], "never")
        self.assertEqual(s.sent["sandboxPolicy"], dict(type="workspaceWrite", networkAccess=False))
        self.assertEqual(self.send(), "unknown")
        self.assertEqual(s.rpc_calls.count("turn/start"), 1)

    def test_ack_during_dispatch_wins(self):
        s = self.fake
        s.on_send = lambda: s.state.update(phase="delivered")
        self.assertEqual(self.send(), "delivered")
        self.assertEqual(s.outputs, [])

    def test_chat_claim_during_preflight_never_sends(self):
        s = self.fake
        s.on_resume = lambda: s.state.update(phase="claimed")
        self.assertEqual(self.send(), "claimed")
        self.assertFalse(s.marker.exists())
        self.assertEqual(s.rpc_calls, ["thread/read", "thread/resume"])

    def test_chat_superseded_or_in_conflict_never_wakes(self):
        s = self.fake
        for change in (dict(channel="chat"), dict(phase="withdrawn"),
                       dict(revision=uuid.uuid4().hex), dict(conflict=True)):
            with self.subTest(change=change), patch.dict(s.state, change):
                self.send()
        self.assertEqual(s.rpc_calls, [])
        self.assertFalse(s.marker.exists())

    def test_busy_then_available(self):
        s = self.fake
        s.mode = "direct"
        s.thread_record["status"]["type"] = "active"
        s.clock.on_sleep = lambda: s.thread_record["status"].update(type="idle")
        s.on_send = lambda: s.state.update(phase="running")
        self.assertEqual(self.send(), "running")
        self.assertEqual(s.clock.seconds, 6)
        self.assertEqual(s.rpc_calls.count("turn/start"), 1)

    def test_marker_after_worker_interruption_does_not_replay(self):
        s = self.fake
        s.marker.touch()
        self.assertEqual(self.send(), "unknown")
        self.assertFalse(s.rpc_calls)

    def test_intent_and_adapter_are_bound_not_interpolated(self):
        s = self.fake
        for source in ("general", "ppt"):
            for action in ("revise", "explore", "discuss", "finalize"):
                s.request.update(source=source)
                s.reply.update(intent=action, choices=[dict(decision="reject")])
                text = wake.prompt_v2(s.number, s.rev, s.request, s.reply)
                self.assertNotIn("NEVER_INCLUDE", text)
                self.assertIn("intent=" + action, text)
                args = f"{s.number} --revision {s.rev} --claim $claim"
                self.assertEqual(f"receive {args}" in text, source == "general")
                self.assertEqual(f"start {args}" in text, source == "general")
                self.assertEqual(f"receive-v2 {args}" in text, source == "ppt")
                if source == "ppt":
                    route = f"validation/atlas/requests/{s.number}.json"
                    self.assertLess(text.index(route), text.index(f"$deck receive-v2 {args}"))
                    self.assertEqual(text.count("receive-v2 "), 1)
                    self.assertNotIn("返回 running", text)
                    if action == "finalize":
                        self.assertIn(f"$deck publish-v2 {args}", text)
                    elif action == "discuss":
                        self.assertIn(f"finish {args} --outcome done", text)
                    else:
                        self.assertIn("$deck review $preview", text)
                        self.assertIn(f"--parent {args}", text)
                self.assertEqual("--parent" in text, action in ("revise", "explore"))
                self.assertEqual("publish-v2" in text, action == "finalize" and source == "ppt")
                self.assertEqual("atlas-ppt" in text, source == "ppt")
                self.assertNotIn("bridge.py", text)


class LedgerTransportTests(unittest.TestCase):
    """Real v2 transaction and read-only desktop projection, fake app-server."""

    def setUp(self):
        import review
        self.review = review
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        root = Path(temp.name)
        self.root = root / "reviews-v2"
        s = self.fake = Session(self.root / uuid.uuid4().hex)
        s.thread_record["cwd"] = str(Path.cwd())
        self.enterContext(patch.dict(os.environ, CODEX_THREAD_ID=s.thread))
        self.enterContext(patch.object(wake, "connect", s.connect))
        self.enterContext(patch.object(wake, "time", s.clock))
        self.enterContext(patch.object(wake.subprocess, "Popen", side_effect=AssertionError("live RPC")))
        image, notes = root / "preview.png", root / "notes.json"
        image.write_bytes(b"\x89PNG\r\n\x1a\nFixture")
        wake.write(notes, {image.name: dict(heading="A", reason="fixture", tradeoff="fixture", refs=[])})
        self.cli("send", "--project", "test", "--key", s.number, "--kind", "single",
                 "--question", "test", "--edition", "one", "--notes", str(notes), str(image))
        self.folder = self.root / s.number
        digest = wake.read(self.folder / "request.json")["variants"][0]["hash"]
        self.reply = dict(id=s.number, revision=s.rev, intent="revise",
                          choices=[dict(hash=digest, decision="keep", marks=[])])
        with patch.object(sys, "stdin", io.StringIO(json.dumps(self.reply))):
            self.assertTrue(self.cli("submit", s.number, "--channel", "atlas")["wake"])
        self.claim = (s.number, "--revision", s.rev, "--claim", uuid.uuid4().hex)

    def cli(self, *args):
        with redirect_stdout(io.StringIO()) as out:
            rc = self.review.main(["--root", str(self.root), *args])
        self.assertEqual(rc, 0, out.getvalue())
        return json.loads(out.getvalue())

    def phase(self):
        return wake.read(self.folder / "state.json")["phase"]

    def send(self):
        s = self.fake
        wake.run_v2(self.root, s.number, s.rev, s.thread)
        return self.phase()

    def test_late_original_claim_recovers_unknown(self):
        s = self.fake
        s.clock.on_sleep = lambda: setattr(s.clock, "seconds", 601)
        self.assertEqual(self.send(), "unknown")
        self.assertEqual(self.cli("receive", *self.claim)["status"], "received")
        self.assertEqual(self.send(), "claimed")
        self.assertEqual(self.cli("start", *self.claim)["status"], "running")
        self.assertEqual(self.cli("finish", *self.claim, "--outcome", "done")["status"], "done")
        self.assertEqual(self.send(), "done")
        self.assertEqual(s.rpc_calls.count("thread/queue/add"), 1)

    def test_replaced_during_queue_call_never_flips_newer_decision(self):
        s = self.fake
        s.on_send = lambda: self.cli("submit", s.number, "--channel", "chat", "--base", s.rev,
                                     "--intent", "discuss", "--feedback", "why")
        self.assertEqual(self.send(), "submitted")
        state = self.cli("status", s.number)
        self.assertEqual(state["channel"], "chat")
        self.assertNotEqual(state["revision"], s.rev)
        self.assertEqual(self.send(), "submitted")
        self.assertEqual(s.rpc_calls.count("thread/queue/add"), 1)

    def test_queue_unavailable_then_claimed_while_retrying(self):
        s = self.fake
        s.on_send = Mock(side_effect=wake.QueueUnavailable("thread/queue/add"))
        self.assertEqual(self.send(), "failed")
        self.assertFalse(s.marker.exists())
        s.on_send = lambda: self.cli("receive", *self.claim)
        self.assertEqual(self.send(), "claimed")
        self.assertEqual(s.rpc_calls.count("thread/queue/add"), 2)

    def test_withdrawn_during_resume_never_sends(self):
        s = self.fake
        s.on_resume = lambda: self.cli("withdraw", s.number, "--revision", s.rev, "--channel", "atlas")
        self.assertEqual(self.send(), "withdrawn")
        self.assertFalse(s.marker.exists())
        self.assertNotIn("thread/queue/add", s.rpc_calls)


if __name__ == "__main__":
    unittest.main()
