"""Use only temporary review manifests and a synthetic local library."""
from argparse import Namespace
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

import bridge


class ReviewNotesTests(unittest.TestCase):
    def setUp(self):
        tmp = TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.base = root = Path(tmp.name)
        test_root = patch.object(bridge, "ROOT", root / "reviews")
        test_root.start()
        self.addCleanup(test_root.stop)
        self.payload = dict(heading="标题", reason="意图和做法", tradeoff="取舍", refs=[])
        self.file = root / "example.png"
        self.file.write_bytes(b"\x89PNG\r\n\x1a\nexample")
        self.args = Namespace(root=bridge.ROOT, project="test", manual=True, parent=None,
                              revision=None, edition="test", images=[self.file], notes=root / "notes.json")

    def deliver(self):
        bridge.write(self.args.notes, {self.file.name: self.payload})
        result = bridge.send(self.args)
        self.assertTrue(result["annotated"])
        folder = bridge.ROOT / result["id"]
        request = bridge.read(folder / "request.json")
        self.assertEqual(request["id"], folder.name)
        return folder, request["variants"][0]["notes"]

    def test_no_reference(self):
        self.assertEqual(self.deliver()[1], self.payload)

    def test_missing_description(self):
        self.args.images.append(self.file)
        with self.assertRaises(ValueError):
            self.deliver()

    def test_unavailable_reference(self):
        self.payload["refs"] = [dict(id="001/99", use="示例")]
        with self.assertRaises(ValueError):
            self.deliver()
        self.assertEqual(list(bridge.ROOT.iterdir()), [])

    def test_invalid_compare(self):
        self.payload.update(compare="../example.png", label="对照")
        with self.assertRaises(ValueError):
            self.deliver()

    def test_snapshot(self):
        original = self.file.read_bytes()
        (self.base / "01.jpg").write_bytes(original)
        bridge.write(self.base / "data.json", [dict(name="作品", author="作者", year="1958",
                     note="位置", url="https://access.posterhouse.org/")])
        self.payload.update(refs=[dict(id="001/01", use="构图")], compare=self.file.name, label="对照")
        folder, notes = self.deliver()
        (self.base / "01.jpg").write_bytes(b"new")
        self.assertEqual((folder / notes["refs"][0]["image"]).read_bytes(), original)
        self.assertEqual((folder / notes["compare"]).read_bytes(), original)


if __name__ == "__main__":
    unittest.main()
