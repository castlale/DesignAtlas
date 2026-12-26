"""Isolated lookup checks, including clean clones without desktop data."""
import hashlib
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

import find_references as find


class ReferenceTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        work = dict(id="index", name="图例", title="先读哪行", author="Author", year="2026",
                    note="视线与文字", tip="隐藏标题", url="https://example.org/")
        self.topic = dict(id="003", title="Example", works=[work])
        for file in ["swiss.html", "memphis.html"]:
            self.put(file, "const works=" + json.dumps([work]*12) + ";")
        self.day = "2026-12-16"
        self.md = f"docs/daily/{self.day}.md"
        self.text = "# " + self.day + "｜日稿\n## 三件作品\n" + "".join(
            f"### {n}. 作品{n}\n说明{n}\n" for n in range(1, 4)) + "## 深研｜未入作品段\n"

    def put(self, path, text):
        file = self.root / path
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_bytes(text.encode())
        return file

    def sync(self):
        self.put(self.md, self.text)
        raw = self.text.encode()
        blob = hashlib.sha1(b"blob %d\0" % len(raw) + raw).hexdigest()
        body = self.put(".local/daily-synced/body.txt", self.text.replace("### ", "").replace("## ", "").removeprefix("# "))
        digest = hashlib.sha256(body.read_bytes()).hexdigest().upper()
        record = dict(status="synced", source=self.md, txt=body.name, blob=blob,
                      sha256=digest, verified_sha256=digest)
        self.put(".local/daily-synced/" + self.day + ".json", json.dumps(record))
        return body

    def test_public_and_private(self):
        self.put("topics/003/index.json", json.dumps(self.topic))
        self.put(self.md, self.text)
        for path in ["reviews/secret/request.json", "topic-inbox/004/index.json", "feedback.txt"]:
            self.put(".local/" + path, "私密样本")
        rows, gaps = find.catalog(self.root)
        self.assertEqual((len(rows), gaps), (28, []))
        self.assertEqual(find.search(rows, ["ＥＸＡＭＰＬＥ", "文字"])[0][1], "003/index")
        self.assertEqual(find.search(rows, ["私密样本", "未入作品段"]), [])

    def test_versioned_topic_replaces_duplicate(self):
        self.put("topics/003/index.json", json.dumps(self.topic))
        raw = json.dumps(dict(self.topic, title="已接入", commit="a"*40))
        version = hashlib.sha256(raw.encode()).hexdigest().upper()
        self.put(".local/topics/003/current", version)
        file = self.put(".local/topics/003/" + version + ".json", raw)
        rows, gaps = find.catalog(self.root)
        self.assertEqual((len(rows), gaps), (25, []))
        self.assertEqual(find.search(rows, ["已接入"])[0][1], "003/index")
        file.write_bytes(b"bad")
        rows, gaps = find.catalog(self.root)
        self.assertEqual((len(rows), len(gaps)), (24, 1))

    def test_verified_day_and_drift(self):
        body = self.sync()
        rows, gaps = find.catalog(self.root)
        self.assertEqual((len(rows), gaps), (27, []))
        self.assertEqual(find.search(rows, ["说明2"])[0][0], "已核验日稿")
        self.put(self.md, self.text + "\n")
        self.assertEqual(len(find.catalog(self.root)[0]), 24)
        self.put(self.md, self.text)
        body.write_bytes(b"bad")
        self.assertEqual(len(find.catalog(self.root)[0]), 24)

    def test_published_trial_still_searchable_by_local_id(self):
        formal = ("仓库专题", "003/tracks", "剪辑", "2026-12-14 查阅 灰阶", "https://example.org/")
        trial = ("本机试刊", "L03/tracks", "剪辑", "12.14 查阅 灰阶", "https://example.org/")
        rows = find.merge_trials([formal, trial])
        self.assertEqual(len(rows), 1)
        self.assertEqual(find.search(rows, ["L03/tracks"])[0][1], "003/tracks")
        self.assertEqual(len(find.merge_trials([formal, (*trial[:3], "另一种观察", trial[-1])])), 2)

    def test_pending_or_broken_day(self):
        self.put(self.md, self.text)
        pending = self.put(".local/daily-pending/" + self.day + ".json", "{}")
        rows, gaps = find.catalog(self.root)
        self.assertEqual((len(rows), len(gaps)), (24, 1))
        pending.unlink()
        self.put(self.md, self.text.replace("### 2.", "### 1."))
        rows, gaps = find.catalog(self.root)
        self.assertEqual((len(rows), len(gaps)), (24, 1))


if __name__ == "__main__":
    unittest.main()
