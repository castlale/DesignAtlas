"""Search research texts only. No network, index files or user archives."""
import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path
import re
import sys
import unicodedata

ROOT = Path(__file__).resolve().parents[1]


def safe(root, path):
    current = root
    for part in path.relative_to(root).parts:
        current /= part
        if part == ".." or current.is_symlink() or current.is_junction():
            raise ValueError("跳过重定向路径")
    return path


def load(root, path, expected=None):
    raw = safe(root, path).read_bytes()
    if expected is not None and hashlib.sha256(raw).hexdigest().upper() != expected:
        raise ValueError("摘要不符")
    return raw.decode("utf-8-sig")


def topic_rows(code, title, works, label):
    rows = []
    seen = set()
    for i, work in enumerate(works, 1):
        key = f"{i:02}" if code in ("001", "002") else work["id"]
        if not re.fullmatch("[a-z0-9-]+", key) or key in seen:
            raise ValueError("作品编号无效或重复")
        seen.add(key)
        name = " · ".join([title, work["name"], work["title"]])
        body = " ".join(work[k] for k in ("author", "year", "note", "tip"))
        rows.append((label, code + "/" + key, name, body, work["url"]))
    if not rows or (code in ("001", "002") and len(rows) != 12):
        raise ValueError("作品数量异常")
    return rows


def topic(root, code):
    installed = root / ".local/topics" / code
    if safe(root, installed).exists():
        version = load(root, installed / "current")
        if not re.fullmatch("[A-F0-9]{64}", version):
            raise ValueError("专题版本无效")
        data = json.loads(load(root, installed / (version + ".json"), version))
        if not (data["commit"] == "local" if code.startswith("L") else
                re.fullmatch(r"(?:[0-9a-f]{40}|local:[0-9a-f]{64})", data["commit"])):
            raise ValueError("专题来源与编号不符")
        label = "本机试刊" if code.startswith("L") else "已接入专题"
    else:
        data = json.loads(load(root, root / "topics" / code / "index.json"))
        label = "仓库专题"
    if data["id"] != code:
        raise ValueError("专题编号不符")
    return topic_rows(code, data["title"], data["works"], label)


def daily(root, day):
    record = root / ".local/daily-synced" / (day + ".json")
    source = "docs/daily/" + day + ".md"
    md = safe(root, root / source)
    if safe(root, root / ".local/daily-pending" / record.name).exists():
        raise ValueError("有待核验日稿")
    if safe(root, record).exists():
        data = json.loads(load(root, record))
        name = data["txt"]
        if (data["status"] != "synced" or data["source"] != source or
                not re.fullmatch(r'[^/\\:]+\.txt', name) or data["verified_sha256"] != data["sha256"]):
            raise ValueError("日稿核验记录异常")
        text = load(root, record.with_name(name), data["sha256"])
        if md.exists():
            raw = md.read_bytes().replace(b"\r\n", b"\n")
            if hashlib.sha1(b"blob %d\0" % len(raw) + raw).hexdigest() != data["blob"]:
                raise ValueError("仓库日稿与本机版本不一致")
        label = "已核验日稿"
    else:
        text = load(root, md)
        label = "仓库日稿"
    if not text.removeprefix("# ").startswith(day):
        raise ValueError("日稿日期不符")
    main = re.split(r"(?m)^(?:## (?!三件作品)|深研[｜|])", text, maxsplit=1)[0]
    parts = re.split(r"(?m)^(?:### )?([0-9]+)[.、．]\s*([^\n]+)\n", main)
    if parts[1::3] != ["1", "2", "3"]:
        raise ValueError("无法识别三件作品")
    return [(label, day + " #" + n, title.strip(), body, source if md.exists() else str(record.with_name(name)))
            for n, title, body in zip(parts[1::3], parts[2::3], parts[3::3])]


def catalog(root=ROOT):
    rows, warnings = [], []

    def include(key, reader, *args):
        try:
            rows.extend(reader(*args))
        except (OSError, ValueError, TypeError, KeyError, IndexError, AttributeError) as error:
            detail = str(error) if type(error) is ValueError else type(error).__name__
            warnings.append(f"{key} · {detail}")

    def classic(code, title, file):
        content = load(root, root / file)
        works, _ = json.JSONDecoder().raw_decode(content.split("const works=", 1)[1].lstrip())
        return topic_rows(code, title, works, "基础专题")

    def names(directory, pattern):
        try:
            folder = safe(root, root / directory)
            if folder.is_dir():
                return {p.stem for p in folder.iterdir() if re.fullmatch(pattern, p.name)}
        except (OSError, ValueError):
            warnings.append(directory + " · 目录不可用")
        return set()

    include("001", classic, "001", "瑞士国际主义", "swiss.html")
    include("002", classic, "002", "孟菲斯", "memphis.html")
    codes = names("topics", "[0-9]{3}") | names(".local/topics", "[0-9]{3}|L[0-9]{2}")
    for code in sorted(codes - {"000", "001", "002"}):
        include(code, topic, root, code)
    days = set()
    for directory, ext in [("docs/daily", "md"), (".local/daily-synced", "json"), (".local/daily-pending", "json")]:
        days.update(names(directory, r"[0-9]{4}-[0-9]{2}-[0-9]{2}\." + ext))
    for day in sorted(days, reverse=True):
        include(day, daily, root, day)
    return merge_trials(rows), warnings


def merge_trials(rows):
    """Keep the published entry and its local illustration ID when a trial is promoted."""
    published, result = {}, []
    for label, key, name, body, url in rows:
        # Trial bylines abbreviate the publication's YYYY-MM-DD access date as MM.DD.
        byline = re.sub(r"\b\d{4}-(\d{2})-(\d{2}) 查阅", r"\1.\2 查阅", body, count=1)
        identity = (key.partition("/")[2], name, url, byline)
        if label == "本机试刊" and identity in published:
            pos = published[identity]
            source, code, title, text, link = result[pos]
            result[pos] = (source, code, title + " 〔本机试刊 " + key + "〕", text, link)
            continue
        if label in ("仓库专题", "已接入专题"):
            published[identity] = len(result)
        result.append((label, key, name, body, url))
    return result


def normalize(text):
    return unicodedata.normalize("NFKC", text).casefold()


def search(rows, words):
    terms = {normalize(w.strip()) for w in words if w.strip()}
    if not terms:
        raise ValueError("需要检索词")
    ranked = []
    for row in rows:
        _, key, title, body, _ = row
        heading, content = normalize(key + " " + title), normalize(body)
        matches = sum(t in heading or t in content for t in terms)
        if matches:
            ranked.append(((matches, sum(t in heading for t in terms)), row))
    return [r for _, r in sorted(ranked, key=lambda item: item[0], reverse=True)]


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("terms", nargs="+")
    parser.add_argument("--limit", type=int, default=6)
    args = parser.parse_args()
    if args.limit < 1:
        parser.error("limit 至少为 1")
    rows, warnings = catalog()
    hits = search(rows, args.terms)
    print("作品", len(rows), dict(Counter(row[0] for row in rows)), "匹配", len(hits))
    for warning in warnings:
        print("未覆盖", warning)
    for label, key, title, body, locator in hits[:args.limit]:
        excerpt = " ".join(body.split())
        if "日稿" in label and "观察" in excerpt:
            excerpt = excerpt[excerpt.index("观察"):]
        print(json.dumps(dict(source=label, key=key, title=title, text=excerpt[:200],
                              locator=locator), ensure_ascii=False))
    if not rows:
        sys.exit(1)
