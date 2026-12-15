"""Install a reviewed, staged topic locally. No network or Eagle access."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import tempfile
from urllib.parse import urlsplit

ROOT = Path(__file__).resolve().parents[1] / ".local"


def read(path, limit):
    if path.is_symlink() or not 0 < path.stat().st_size <= limit:
        raise ValueError(f"文件大小或路径异常: {path.name}")
    return path.read_bytes()


def store(folder, data, suffix):
    name = hashlib.sha256(data).hexdigest().upper() + suffix
    path = folder / name
    if not path.exists():
        with path.open("xb") as f:
            f.write(data)
    if path.read_bytes() != data:
        raise ValueError(f"文件被修改，保留原件: {path.name}")
    return name


def install(number, commit, root=ROOT):
    trial = bool(re.fullmatch(r"L[0-9]{2}", number))
    if not trial and (not re.fullmatch(r"[0-9]{3}", number) or int(number) < 3):
        raise ValueError("专题编号从 003 开始")
    if not (commit == "local" if trial else re.fullmatch(r"[0-9a-f]{40}", commit)):
        raise ValueError("需要完整的 Git 提交编号")
    src = root / "topic-inbox" / number
    dest = root / "topics" / number
    for p in (src, dest, src.parent, dest.parent):
        if p.is_symlink() or p.is_junction():
            raise ValueError("不接受链接目录")
    raw = read(src / "index.json", 512_000)
    data = json.loads(raw.decode("utf-8-sig"))
    article = read(src / "README.md", 1_000_000).decode("utf-8-sig").strip()
    web = read(src / "index.html", 16_000_000)
    if not isinstance(data, dict) or data.get("id") != number or not article:
        raise ValueError("专题编号或正文不匹配")
    if not re.search(r"<html\b", web.decode("utf-8-sig"), re.I):
        raise ValueError("缺少完整的交互网页")

    def field(obj, key):
        value = obj.get(key)
        if not isinstance(value, str) or not value.strip():
            raise ValueError(f"缺少字段 {key}")
        return value.strip()

    topic = dict(id=number, commit=commit, title=field(data, "title"),
                 summary=field(data, "summary"), article=article, works=[])
    if "presentation" in data:
        mode = field(data, "presentation")
        if mode not in ("contrast", "radial", "panels"):
            raise ValueError("未知的界面实验")
        topic["presentation"] = mode
    if "palette" in data:
        palette = data["palette"]
        if (not isinstance(palette, list) or not 1 <= len(palette) <= 4 or
                not all(isinstance(c, str) and re.fullmatch(r"#[a-fA-F0-9]{6}", c) for c in palette)):
            raise ValueError("专题取色需要 1 到 4 个六位色值")
        topic["palette"] = palette
    if not isinstance(data.get("works"), list) or not data["works"]:
        raise ValueError("缺少作品列表")
    seen = set()
    images = {}
    for row in data["works"]:
        if not isinstance(row, dict):
            raise ValueError("作品格式错误")
        work = {k: field(row, k) for k in "id name author year title note tip url".split()}
        key = work["id"]
        if not re.fullmatch("[a-z0-9][a-z0-9-]{0,47}", key) or key in seen:
            raise ValueError(f"无效或重复的作品编号 {key}")
        seen.add(key)
        if "focus" in row:
            box = row["focus"]
            if (not isinstance(box, list) or len(box) != 4 or
                    not all(type(n) is int and 0 <= n <= 100 for n in box) or
                    min(box[2:]) < 5 or box[0]+box[2] > 100 or box[1]+box[3] > 100):
                raise ValueError(f"局部范围越界 {key}")
            work["focus"] = box
        link = urlsplit(work["url"])
        if link.scheme != "https" or not link.hostname or link.username is not None:
            raise ValueError("请填写原始 HTTPS 出处")
        for ext in (".jpg", ".png"):
            path = src / (key + ext)
            if path.exists():
                image = read(path, 16_000_000)
                if key in images or not image.startswith(b"\xff\xd8\xff" if ext == ".jpg" else b"\x89PNG\r\n\x1a\n"):
                    raise ValueError(f"图例冲突或格式错误 {key}")
                images[key] = (image, ext)
        topic["works"].append(work)

    dest.mkdir(parents=True, exist_ok=True)
    pointer = dest / "current"
    old = None
    if pointer.exists():
        old = read(pointer, 64).decode("ascii")
        if not re.fullmatch("[A-F0-9]{64}", old) or hashlib.sha256(read(dest / (old + ".json"), 5_000_000)).hexdigest().upper() != old:
            raise ValueError("先核查原专题的手工改动")
    for work in topic["works"]:
        if work["id"] in images:
            work["image"] = store(dest, *images[work["id"]])
    topic["html"] = store(dest, web, ".html")
    version = store(dest, json.dumps(topic, ensure_ascii=False).encode(), ".json")[:-5]
    # Publish only after every referenced file is present. Keep older images for saved boards.
    if old != version:
        with tempfile.NamedTemporaryFile(dir=dest, delete=False) as f:
            f.write(version.encode("ascii"))
        Path(f.name).replace(pointer)
    return dict(id=number, commit=commit, version=version, works=len(seen), images=len(images),
                missing=sorted(seen - images.keys()))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("number")
    parser.add_argument("commit")
    args = parser.parse_args()
    print(json.dumps(install(args.number, args.commit), ensure_ascii=False))
