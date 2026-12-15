"""Attach a reviewed local JPEG/PNG to one specific verified issue and source."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
from urllib.parse import urlparse
import uuid

BASE = Path(__file__).resolve().parents[1] / ".local"


def digest(data):
    return hashlib.sha256(data).hexdigest().upper()


def attach(day, source, image_url, caption, image):
    if not re.fullmatch(r"[0-9]{4}-[0-9]{2}-[0-9]{2}", day):
        raise ValueError("日期无效")
    for url in (source, image_url):
        parts = urlparse(url)
        if parts.scheme not in ("http", "https") or not parts.hostname or parts.username:
            raise ValueError("出处链接无效")
    synced = BASE / "daily-synced"
    record = json.loads((synced / f"{day}.json").read_text(encoding="utf-8-sig"))
    name = record["txt"]
    if (Path(name).name != name or not name.lower().endswith(".txt")
            or record["source"] != f"docs/daily/{day}.md" or record["status"] != "synced"):
        raise ValueError("日稿记录无效")
    text = (synced / name).read_bytes()
    sha = digest(text)
    if sha != record["sha256"].upper() or sha != record["verified_sha256"].upper():
        raise ValueError("日稿未通过核验")
    if source not in re.findall(r'https?://[^\s<>"「」。，、；）]+', text.decode("utf-8-sig")):
        raise ValueError("来源不在本期日稿中")
    if not caption.strip() or image.stat().st_size > 16000000:
        raise ValueError("缺少图注或文件过大")
    data = image.read_bytes()
    if data.startswith(b"\xff\xd8\xff"):
        suffix = ".jpg"
    elif data.startswith(b"\x89PNG\r\n\x1a\n"):
        suffix = ".png"
    else:
        raise ValueError("需要 JPEG 或 PNG 原图")
    directory = BASE / "daily-art" / day / sha
    directory.mkdir(parents=True, exist_ok=True)
    index = directory / "index.json"
    entries = json.loads(index.read_text(encoding="utf-8")) if index.exists() else []
    key = digest(data)
    target = directory / (key + suffix)
    if target.exists():
        if digest(target.read_bytes()) != key:
            raise ValueError("已有图例被改动，保留原件")
    else:
        with target.open("xb") as stream:
            stream.write(data)
    entry = dict(source=source, url=image_url, caption=caption.strip(), file=target.name)
    for i, old in enumerate(entries):
        if old["source"] == source and (old["url"] == image_url or old["file"] == target.name):
            entries[i] = entry
            break
    else:
        entries.append(entry)
    tmp = directory / (uuid.uuid4().hex + ".tmp")
    try:
        tmp.write_text(json.dumps(entries, ensure_ascii=False, indent=2), encoding="utf-8")
        os.replace(tmp, index)
    finally:
        tmp.unlink(missing_ok=True)
    return len(entries)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("date")
    parser.add_argument("source")
    parser.add_argument("image_url")
    parser.add_argument("caption")
    parser.add_argument("image", type=Path)
    args = parser.parse_args()
    print(attach(args.date, args.source, args.image_url, args.caption, args.image))
