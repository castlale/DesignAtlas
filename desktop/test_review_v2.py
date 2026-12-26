"""Exercise the review CLI against disposable local data. Never launch wake.py."""
import base64
from concurrent.futures import ThreadPoolExecutor
import hashlib
import io
import json
import os
from pathlib import Path
import sqlite3
import subprocess
import sys
from tempfile import TemporaryDirectory
from threading import Barrier
import unittest
from unittest.mock import patch
from uuid import uuid4

import bridge
import review
import review_metrics


THREAD = "00000000-0000-4000-8000-000000000001"
OTHER = "00000000-0000-4000-8000-000000000002"
PNG = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=")


def uid():
    return uuid4().hex


class ReviewTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.base = Path(temp.name)
        self.root = self.base / "reviews-v2"
        self.key, self.rev, self.claim = uid(), uid(), uid()
        self.folder = self.root / self.key
        for change in (patch.dict(os.environ, CODEX_THREAD_ID=THREAD),
                       patch.object(bridge, "ROOT", self.base / "reviews"),
                       patch.object(review, "ROOT", self.root)):
            change.start()
            self.addCleanup(change.stop)

    def call(self, *args, data=None, reject=False):
        stdin = io.TextIOWrapper(io.BytesIO(json.dumps(data, ensure_ascii=False).encode()), encoding="utf-8")
        stdout = io.TextIOWrapper(io.BytesIO(), encoding="utf-8", write_through=True)
        stderr = io.TextIOWrapper(io.BytesIO(), encoding="utf-8", write_through=True)
        with stdin, stdout, stderr, patch.multiple(sys, stdin=stdin, stdout=stdout, stderr=stderr):
            code = review.main(["--root", str(self.root), *map(str, args)])
            stdout.flush()
            stderr.flush()
            output = stdout.buffer.getvalue().decode()
            detail = stderr.buffer.getvalue().decode() + output
            self.assertEqual(code, 1 if reject else 0, (args, detail))
            if not reject:
                return json.loads(output)

    def race(self, first, second):
        # Distinct interpreters, SQLite connections and working handles, same inbox.
        barrier = Barrier(2)

        def run(args):
            barrier.wait(timeout=10)
            return subprocess.run([sys.executable, "-B", "-X", "utf8", str(Path(review.__file__).resolve()),
                                   "--root", str(self.root), *map(str, args)], input="",
                                  encoding="utf-8", capture_output=True, timeout=20)

        with ThreadPoolExecutor(max_workers=2) as pool:
            results = list(pool.map(run, (first, second)))
        for result in results:
            self.assertNotIn("Traceback", result.stderr)
        return results

    def send_args(self, count=1, kind="single", key=None, edition="第一版", extra=()):
        images = [self.base / f"view-{i}.png" for i in range(count)]
        for image in images:
            image.write_bytes(PNG)  # Equal bytes on different pages must not merge choices.
        notes = self.base / "notes.json"
        bridge.write(notes, {image.name: dict(heading="试排", reason="对照", tradeoff="留白", refs=[])
                             for image in images})
        return ["send", "--key", key or self.key, "--project", "Example", "--edition", edition,
                "--kind", kind, "--question", "采用哪版？", "--notes", notes, *extra, *images]

    def reply(self, *decisions, intent="revise", feedback="调整明暗"):
        items = bridge.read(self.folder / "request.json")["variants"]
        return dict(id=self.key, revision=self.rev, intent=intent, feedback=feedback, choices=[
            dict(hash=v["hash"], decision=d, marks=[], feedback="")
            for v, d in zip(items, decisions, strict=True)])

    def submit(self, reply, base=None, reject=False):
        flags = ["--base", base] if base else []
        return self.call("submit", self.key, "--channel", "atlas", *flags, data=reply, reject=reject)

    def action(self, name, *args, claim=None, reject=False):
        return self.call(name, self.key, "--revision", self.rev, "--claim", claim or self.claim,
                         *args, reject=reject)

    def state(self):
        state = review.status(self.root, self.key)
        self.assertEqual(bridge.read(self.folder / "state.json"), state)
        return state

    def begin(self):
        self.call(*self.send_args())
        self.submit(self.reply("keep"))
        self.action("receive")
        self.action("start")

    def test_metrics_cli_empty_old_and_read_only(self):
        def read_report():
            p = subprocess.run([sys.executable, "-B", "-X", "utf8", review_metrics.__file__,
                                "--root", str(self.root)], capture_output=True, encoding="utf-8", timeout=15)
            self.assertEqual((p.returncode, p.stderr), (0, ""))
            return json.loads(p.stdout)
        empty = read_report()
        self.assertFalse(self.root.exists())
        for channel in ("chat", "atlas"):
            self.assertEqual(len(empty[channel]), 3)
            for metric in empty[channel].values():
                self.assertEqual(metric, dict(count=0, medianSeconds=None, maxSeconds=None))
        self.root.mkdir()
        path = self.root / "reviews.sqlite3"
        legacy = sqlite3.connect(path)
        legacy.execute("CREATE TABLE old_store(key TEXT)")
        legacy.close()
        before = path.read_bytes()
        self.assertEqual(read_report(), empty)
        self.assertEqual(path.read_bytes(), before)
        self.begin()
        self.action("finish", "--outcome", "done")
        before = path.read_bytes()
        summary = read_report()
        self.assertEqual(summary["atlas"]["claimedToResult"]["count"], 1)
        self.assertEqual(summary["atlas"]["queuedToClaimed"]["count"], 0)
        self.assertEqual(path.read_bytes(), before)
        for value in (self.key, self.rev, self.claim, THREAD, "调整明暗", str(self.base)):
            self.assertNotIn(value, json.dumps(summary, ensure_ascii=False))

    def test_metrics_first_transition_retained_through_retry_and_duplicate_claims(self):
        self.call(*self.send_args())
        self.assertIsNone(self.state()["updatedAt"])
        times = [f"2026-01-02T00:00:{s:02}.123Z" for s in (0, 1, 2, 3, 7, 9, 14)]
        with patch.object(review, "utc_now", side_effect=times):
            a = self.reply("keep")
            self.submit(a)
            self.submit(a)
            self.assertEqual(self.state()["updatedAt"], times[0])
            for phase in ("failed", "submitted", "queued"):
                self.assertTrue(review.set_transport(self.root, self.key, self.rev, phase))
            self.assertEqual(self.state()["updatedAt"], times[3])
            self.assertIsNone(self.state()["claimedAt"])
            for action in ("receive", "start"):
                self.action(action)
                self.action(action)
            for _ in range(2):
                self.action("finish", "--outcome", "done")
            state = self.state()
            self.assertEqual((state["updatedAt"], state["claimedAt"]), (times[-1], times[4]))
        self.assertEqual(review_metrics.summarize(self.root)["atlas"], {
            "submittedToQueued": dict(count=1, medianSeconds=3, maxSeconds=3),
            "queuedToClaimed": dict(count=1, medianSeconds=4, maxSeconds=4),
            "claimedToResult": dict(count=1, medianSeconds=7, maxSeconds=7)})

    def test_metrics_separate_channels_and_aggregate_across_revisions(self):
        self.call(*self.send_args())
        base = None
        for i, channel in enumerate(("atlas", "atlas", "chat")):
            self.rev, self.claim = uid(), uid()
            seconds = ([0, 1, 3, 5, 6], [0, 4, 9, 13, 21], [0, 2, 3, 11])[i]
            times = [f"2026-01-02T00:0{i}:{s:02}.000Z" for s in seconds]
            with patch.object(review, "utc_now", side_effect=times):
                if channel == "atlas":
                    self.submit(self.reply("keep", feedback=f"意见{i}"), base=base)
                    self.assertTrue(review.set_transport(self.root, self.key, self.rev, "queued"))
                else:
                    self.call("submit", self.key, "--channel", "chat", "--intent", "finalize",
                              "--revision", self.rev, "--base", base)
                self.assertIsNone(self.state()["claimedAt"])
                self.action("receive")
                self.action("start")
                if i == 0:
                    flags = ["--parent", self.key, "--revision", self.rev, "--claim", self.claim]
                    self.call(*self.send_args(key=uid(), extra=flags))
                elif i == 1:
                    self.action("finish", "--outcome", "done")
                else:
                    self.action("finish", "--outcome", "delivered", "--file", self.base / "view-0.png")
                self.assertEqual(self.state()["updatedAt"], times[-1])
            base = self.rev
        report = review_metrics.summarize(self.root)
        self.assertEqual(report["atlas"], {
            "submittedToQueued": dict(count=2, medianSeconds=2.5, maxSeconds=4),
            "queuedToClaimed": dict(count=2, medianSeconds=3.5, maxSeconds=5),
            "claimedToResult": dict(count=2, medianSeconds=7.5, maxSeconds=12)})
        self.assertEqual(report["chat"], {
            "submittedToQueued": dict(count=0, medianSeconds=None, maxSeconds=None),
            "queuedToClaimed": dict(count=0, medianSeconds=None, maxSeconds=None),
            "claimedToResult": dict(count=1, medianSeconds=9, maxSeconds=9)})

    def test_metrics_never_publish_rolled_back_parent_or_negative_elapsed(self):
        self.call(*self.send_args())
        with patch.object(review, "utc_now", side_effect=[
                "2026-01-02T00:01:00.000Z", "2026-01-02T00:00:01.000Z"]):
            self.submit(self.reply("open"))
            self.assertTrue(review.set_transport(self.root, self.key, self.rev, "queued"))
        self.action("receive")
        self.action("start")
        before = self.state()
        child = uid()
        (self.root / child).mkdir()
        bridge.write(self.root / child / "state.json", {})
        flags = ["--parent", self.key, "--revision", self.rev, "--claim", self.claim]
        self.call(*self.send_args(key=child, extra=flags), reject=True)
        self.assertEqual(self.state(), before)
        report = review_metrics.summarize(self.root)["atlas"]
        self.assertEqual(report["submittedToQueued"]["count"], 0)
        self.assertEqual(report["claimedToResult"]["count"], 0)

    def test_concurrent_sends_reuse_key_but_changed_payload_cannot(self):
        args = self.send_args()
        one, two = self.race(args, args)
        for p in (one, two):
            self.assertEqual(p.returncode, 0, p.stderr + p.stdout)
            self.assertEqual(json.loads(p.stdout)["status"], "ready")
        self.assertEqual(json.loads(one.stdout)["work"], json.loads(two.stdout)["work"])
        self.assertEqual(list(self.root.glob("*/request.json")), [self.folder / "request.json"])
        self.call(*self.send_args(edition="内容不同"), reject=True)
        self.assertEqual(self.state()["phase"], "open")

    def test_repeat_and_equivalent_cross_channel_submission_do_not_wake_twice(self):
        self.call(*self.send_args())
        a = self.reply("keep")
        self.assertTrue(self.submit(a)["wake"])
        self.assertFalse(self.submit(a)["wake"])
        duplicate = self.call("submit", self.key, "--channel", "chat", data=dict(a, revision=uid()))
        self.assertFalse(duplicate["wake"])
        self.assertEqual(duplicate["revision"], self.rev)
        self.assertFalse(self.state()["conflict"])

    def test_chat_then_atlas_approval_never_wakes_and_late_retry_cannot_pause_new_work(self):
        self.call(*self.send_args())
        chat = self.call("submit", self.key, "--channel", "chat", "--intent", "finalize",
                         "--revision", self.rev)
        self.assertFalse(chat["wake"])
        approval = self.reply("keep", intent="finalize", feedback="")
        self.assertFalse(self.submit(approval)["wake"])
        other = dict(approval, revision=uid())
        for _ in range(2):
            reply = self.submit(other)
            self.assertFalse(reply["wake"])
            self.assertEqual((reply["channel"], reply["revision"]), ("chat", self.rev))
        with self.assertRaises(ValueError):
            review.check_delivery(self.root, self.key, self.rev, THREAD)
        self.action("receive")
        self.action("start")
        newer = dict(self.reply("keep", feedback="再微调"), revision=uid())
        self.assertTrue(self.submit(newer, base=self.rev)["wake"])
        self.submit(other, reject=True)
        self.assertEqual(self.state()["phase"], "submitted")
        self.assertEqual(self.state()["revision"], newer["revision"])

    def test_atlas_then_chat_approval_wakes_only_the_first_submission(self):
        self.call(*self.send_args())
        a = self.reply("keep", intent="finalize", feedback="")
        self.assertTrue(self.submit(a)["wake"])
        self.assertTrue(review.set_transport(self.root, self.key, self.rev, "queued"))
        chat = self.call("submit", self.key, "--channel", "chat", "--intent", "finalize")
        self.assertEqual((chat["wake"], chat["channel"], chat["revision"]), (False, "atlas", self.rev))
        self.assertEqual(self.state()["phase"], "queued")
        self.action("receive")
        self.action("receive", claim=uid(), reject=True)
        self.assertFalse(self.submit(dict(a, revision=uid()))["wake"])

    def test_chat_approval_conflict_with_desktop_resolved_in_chat_without_wake(self):
        self.call(*self.send_args())
        self.call("submit", self.key, "--channel", "chat", "--intent", "finalize",
                  "--revision", self.rev)
        alt = dict(self.reply("open", feedback="先改标题"), revision=uid())
        self.submit(alt, reject=True)
        self.assertEqual(self.state()["alternateChannel"], "atlas")
        self.action("receive", reject=True)
        self.call("submit", self.key, "--channel", "chat", "--intent", "finalize", reject=True)
        self.assertEqual(self.state()["alternate"], alt)
        result = self.call("submit", self.key, "--channel", "chat", "--intent", "revise",
                           "--feedback", "先改标题", "--base", self.rev)
        self.assertFalse(result["wake"])
        self.assertNotIn("alternateChannel", self.state())
        self.action("receive", reject=True)
        self.rev = result["revision"]
        self.action("start", reject=True)
        self.action("receive")
        self.action("finish", "--outcome", "done", reject=True)
        self.action("start")
        self.action("finish", "--outcome", "done")
        self.assertEqual(self.state()["phase"], "done")

    def test_stale_input_pauses_until_explicit_resolution(self):
        self.call(*self.send_args())
        self.submit(self.reply("keep"))
        new = dict(self.reply("open", feedback="换背景"), revision=uid())
        self.call("submit", self.key, "--channel", "chat", data=new, reject=True)
        self.assertTrue(self.state()["conflict"])
        self.assertEqual(self.state()["alternateChannel"], "chat")
        self.assertEqual(self.call("status", self.key)["alternate"], new)
        self.action("receive", reject=True)
        fixed = dict(new, revision=uid())
        self.assertTrue(self.submit(fixed, base=self.rev)["wake"])
        self.assertFalse(self.state()["conflict"])
        self.action("receive", reject=True)
        history = self.call("status", self.key, "--history")["history"]
        self.assertEqual([v["competing"] for v in history], [False, True, False])
        self.assertEqual(history[1]["reply"], new)
        self.assertNotIn("history", self.state())
        self.rev = fixed["revision"]
        self.assertEqual(self.action("receive")["feedback"], "换背景")

    def test_unsubmitted_edits_do_not_override_or_revoke_sent_decision(self):
        self.call(*self.send_args())
        sent = self.reply("keep", feedback="淡一些\n保留右侧")
        self.submit(sent)
        draft = dict(sent, revision=uid(), baseRevision=self.rev, feedback="先不要发")
        bridge.write(self.folder / "draft.json", draft)
        self.assertEqual(self.action("receive")["feedback"], sent["feedback"])
        self.action("start")
        self.action("finish", "--outcome", "done")
        self.assertEqual(self.state()["phase"], "done")
        self.assertEqual(bridge.read(self.folder / "draft.json"), draft)

    def test_replay_old_receipt_and_wrong_thread_cannot_execute(self):
        self.call(*self.send_args())
        reply = self.reply("open")
        with patch.dict(os.environ, CODEX_THREAD_ID=OTHER):
            self.call("submit", self.key, "--channel", "chat", data=reply, reject=True)
        self.submit(reply)
        bridge.write(self.folder / "received.json", bridge.receipt(reply))
        self.action("start", reject=True)
        self.action("finish", "--outcome", "done", reject=True)
        with patch.dict(os.environ, CODEX_THREAD_ID=OTHER):
            self.action("receive", reject=True)
            self.call("withdraw", self.key, "--revision", self.rev, "--channel", "chat", reject=True)
        self.assertEqual(self.state()["phase"], "submitted")

    def test_preview_replacement_after_submission_blocks_claim(self):
        self.call(*self.send_args())
        self.submit(self.reply("keep"))
        (self.folder / "01.png").write_bytes(PNG + b"replaced")
        self.action("receive", reject=True)
        with self.assertRaises(ValueError):
            review.check_delivery(self.root, self.key, self.rev, THREAD)

    def test_two_executors_only_one_can_start_and_finish(self):
        self.call(*self.send_args())
        self.submit(self.reply("keep"))
        claims = [self.claim, uid()]
        args = ["receive", self.key, "--revision", self.rev, "--claim"]
        results = self.race(*(args + [claim] for claim in claims))
        self.assertEqual(sorted(r.returncode for r in results), [0, 1], results)
        winner, loser = sorted(range(2), key=lambda i: results[i].returncode)
        self.assertEqual(self.action("receive", claim=claims[winner])["status"], "received")
        self.action("start", claim=claims[loser], reject=True)
        self.action("start", claim=claims[winner])
        self.action("finish", "--outcome", "done", claim=claims[loser], reject=True)
        self.action("finish", "--outcome", "done", claim=claims[winner])
        self.assertEqual(self.state()["phase"], "done")

    def test_late_receipt_corrects_unknown_and_late_transport_cannot_regress(self):
        self.call(*self.send_args())
        self.submit(self.reply("keep"))
        review.set_transport(self.root, self.key, self.rev, "queued")
        review.set_transport(self.root, self.key, self.rev, "unknown")
        self.assertEqual(self.state()["phase"], "unknown")
        self.action("receive")
        self.assertFalse(review.set_transport(self.root, self.key, self.rev, "failed"))
        self.assertEqual(self.state()["phase"], "claimed")

    def test_replacement_during_work_blocks_both_old_completion_and_child(self):
        self.begin()
        new = dict(self.reply("open", feedback="改另一处"), revision=uid())
        self.submit(new, base=self.rev)
        self.action("finish", "--outcome", "done", reject=True)
        child = uid()
        self.call(*self.send_args(key=child, extra=["--parent", self.key, "--revision", self.rev,
                                                   "--claim", self.claim]), reject=True)
        self.assertFalse((self.root / child / "request.json").exists())
        self.assertEqual(self.state()["revision"], new["revision"])

    def test_withdraw_in_flight_rejects_completion(self):
        self.begin()
        self.call("withdraw", self.key, "--revision", self.rev, "--channel", "atlas")
        self.action("finish", "--outcome", "done", reject=True)
        self.assertEqual(self.state()["phase"], "withdrawn")

    def test_valid_child_is_linked_once_and_inherits_work(self):
        self.begin()
        work = bridge.read(self.folder / "request.json")["work"]
        flags = ["--parent", self.key, "--revision", self.rev, "--claim", self.claim]
        child = uid()
        args = self.send_args(key=child, edition="第二版", extra=flags)
        for _ in range(2):
            self.assertEqual(self.call(*args)["work"], work)
        self.call(*self.send_args(key=uid(), edition="第三版", extra=flags), reject=True)
        state = self.state()
        self.assertEqual((state["phase"], state["result"]["id"]), ("review", child))

    def test_second_branch_from_original_keeps_both_results_and_stale_replay_cannot_overwrite(self):
        self.begin()
        old = self.state()["reply"]
        def branch():
            child = uid()
            flags = ["--parent", self.key, "--revision", self.rev, "--claim", self.claim]
            self.call(*self.send_args(key=child, extra=flags))
            return child
        first = branch()
        new = dict(self.reply("keep", feedback="从原稿另试方案"), revision=uid())
        self.submit(new, base=self.rev)
        self.submit(old, reject=True)
        self.action("finish", "--outcome", "done", reject=True)
        self.rev, self.claim = new["revision"], uid()
        self.action("receive")
        self.action("start")
        second = branch()
        self.assertNotEqual(first, second)
        ledger = self.call("status", self.key, "--history")["history"]
        self.assertEqual([entry["result"]["id"] for entry in ledger], [first, second])
        self.assertEqual(self.state()["result"]["id"], second)
        self.assertEqual(bridge.read(self.root / first / "request.json")["parentRevision"], old["revision"])

    def test_discuss_then_chat_continues_and_can_see_only_own_ledger(self):
        self.call(*self.send_args())
        self.submit(self.reply("open", intent="discuss"))
        self.action("receive")
        self.action("start")
        self.call(*self.send_args(key=uid(), extra=["--parent", self.key, "--revision", self.rev,
                                                    "--claim", self.claim]), reject=True)
        self.action("finish", "--outcome", "done")
        follow = self.call("submit", self.key, "--channel", "chat", "--base", self.rev,
                           "--intent", "revise", "--feedback", "按刚才建议修改")
        self.assertFalse(follow["wake"])
        self.rev, self.claim = follow["revision"], uid()
        self.action("receive")
        self.action("start")
        self.action("finish", "--outcome", "done")
        self.assertEqual([a["phase"] for a in self.call("status", self.key, "--history")["history"]],
                         ["done", "done"])
        with patch.dict(os.environ, CODEX_THREAD_ID=OTHER):
            self.call("status", self.key, "--history", reject=True)
            self.call("status", self.key, reject=True)

    def test_concurrent_conflicting_decisions_preserve_both_and_block_execution(self):
        self.call(*self.send_args())
        flags = ["submit", self.key, "--channel", "chat", "--intent", "revise", "--feedback"]
        pair = self.race(flags+["加深"], flags+["减淡"])
        self.assertIn(1, [p.returncode for p in pair])
        record = self.call("status", self.key, "--history")
        self.assertEqual(record["phase"], "conflict")
        self.assertEqual({record[k]["feedback"] for k in ("reply", "alternate")}, {"加深", "减淡"})
        self.rev = record["revision"]
        self.action("receive", reject=True)
        self.assertEqual(bridge.read(self.folder / "state.json")["revision"], self.rev)

    def test_delivery_requires_exact_evidence_and_recovers_after_lost_response(self):
        self.call(*self.send_args())
        self.submit(self.reply("keep", intent="finalize", feedback=""))
        doc = self.base / "poster.png"
        doc.write_bytes(PNG)
        self.action("receive")
        self.action("start")
        self.action("finish", "--outcome", "delivered", reject=True)
        self.action("finish", "--outcome", "done", reject=True)
        args = ("finish", "--outcome", "delivered", "--file", doc)
        self.assertEqual(self.action(*args), self.action(*args))
        doc.write_bytes(PNG + b"modified")
        self.action(*args, reject=True)
        self.action("receive", reject=True)
        self.assertEqual(self.state()["result"]["digest"], hashlib.sha256(PNG).hexdigest())

    def test_group_selection_in_chat_and_inconsistent_atlas_choices(self):
        groups = self.base / "groups.json"
        bridge.write(groups, ["A", "A", "B"])
        self.call(*self.send_args(3, "options", extra=["--groups", groups]))
        self.submit(self.reply("open", "keep", "open"), reject=True)
        result = self.call("submit", self.key, "--channel", "chat", "--intent", "revise",
                           "--feedback", "使用 A", "--select", "2")
        self.assertFalse(result["wake"])
        choices = self.state()["reply"]["choices"]
        self.assertEqual([v["decision"] for v in choices], ["keep", "keep", "open"])
        with self.assertRaises(ValueError):
            review.check_delivery(self.root, self.key, result["revision"], THREAD)

    def test_reject_all_keeps_local_notes_and_explicit_intent(self):
        self.call(*self.send_args())
        reply = self.reply("reject")
        mark = dict(kind="keep", x=.1, y=.1, w=.2, h=.2, feedback="保留局部")
        reply["choices"][0]["marks"].append(mark)
        self.submit(reply)
        received = self.action("receive")
        self.assertEqual(received["intent"], "revise")
        self.assertEqual(received["choices"][0]["marks"][0]["feedback"], mark["feedback"])

    def test_deck_boundaries_partial_approval_and_exact_output(self):
        artifact = self.base / "deck.pptx"
        artifact.write_bytes(b"fixture bytes for file identity only")
        manifest = self.base / "manifest.json"
        pages = [dict(page=i+1, x=(i%2)*.5, y=0, w=.5, h=1) for i in range(3)]
        bridge.write(manifest, dict(source="ppt", artifact=hashlib.sha256(artifact.read_bytes()).hexdigest(),
                                    pages=[pages[:2], pages[2:]]))
        self.call(*self.send_args(2, "deck", extra=["--manifest", manifest]))
        self.submit(self.reply("keep", "open", intent="finalize", feedback=""), reject=True)
        self.call("submit", self.key, "--channel", "chat", "--intent", "finalize", "--select", 1, reject=True)
        for index, x, action in ((0, .4, "revise"), (1, .7, "revise"), (0, .1, "finalize")):
            with self.subTest(sheet=index, left=x, action=action):
                reply = self.reply("keep", "keep", intent=action)
                reply["choices"][index]["marks"].append(dict(kind="change", x=x, y=.2, w=.2, h=.3))
                self.submit(reply, reject=True)
        self.submit(self.reply("keep", "keep", intent="finalize", feedback=""))
        self.action("receive")
        self.action("start")
        wrong = self.base / "changed.pptx"
        wrong.write_bytes(b"wrong version")
        self.action("finish", "--outcome", "delivered", "--file", wrong, reject=True)
        self.action("finish", "--outcome", "delivered", "--file", artifact)
        self.assertEqual(self.state()["phase"], "delivered")


if __name__ == "__main__":
    unittest.main()
