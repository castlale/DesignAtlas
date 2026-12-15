"""Local, explicit handoff between an active Codex task and Design Atlas."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import sys
import time
import uuid

BASE = Path(__file__).resolve().parents[1]
ROOT = (BASE if BASE.name == ".local" else BASE / ".local") / "reviews"


def write(path, value):
    tmp = path.with_name(uuid.uuid4().hex + ".tmp")
    try:
        tmp.write_text(json.dumps(value, ensure_ascii=False, indent=2), encoding="utf-8")
        os.replace(tmp, path)
    finally:
        tmp.unlink(missing_ok=True)


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def batch(root, number):
    if not re.fullmatch("[0-9a-f]{32}", number):
        raise ValueError("评审编号无效")
    return root / number


def current_thread():
    value = os.environ.get("CODEX_THREAD_ID")
    return str(uuid.UUID(value)) if value else None


def bind(folder, thread, cwd, request):
    if (folder / "reply.json").exists():
        raise ValueError("不能绑定已确认的旧稿")
    origin = dict(thread=thread, cwd=str(cwd), digest=hashlib.sha256(request).hexdigest())
    with (folder / "origin.json").open("x", encoding="utf-8") as stream:
        json.dump(origin, stream)


def origin_for(folder):
    source = read(folder / "origin.json")
    if (str(uuid.UUID(source["thread"])) != source["thread"]
            or hashlib.sha256((folder / "request.json").read_bytes()).hexdigest() != source["digest"]):
        raise ValueError("发稿记录不匹配")
    return source


def confirmed(folder, revision):
    reply = read(folder / "reply.json")
    if (reply["revision"] != revision or reply["id"] != folder.name
            or read(folder / "draft.json") != reply):
        raise ValueError("已改选，请等待最新确认")
    return reply


def send(args):
    if not 1 <= len(args.images) <= 12:
        raise ValueError("一次评审需要 1 至 12 张预览图")
    thread = None if args.manual else current_thread()
    number = uuid.uuid4().hex
    if args.parent or args.revision:
        if not args.parent or not args.revision or not thread:
            raise ValueError("下一版需要原对话、轮次和修订号")
        parent = batch(args.root, args.parent)
        if origin_for(parent)["thread"] != thread:
            raise ValueError("无法跨对话回稿")
        confirmed(parent, args.revision)
        args.project = read(parent / "request.json")["project"]
        number = uuid.uuid5(uuid.UUID(args.parent), args.revision).hex
        if (args.root / number / "request.json").exists():
            return dict(id=number, status="already_sent")
    if not args.project:
        raise ValueError("首次送稿需要 --project")
    folder = args.root / number
    for source in args.images:
        if source.suffix.lower() not in (".jpg", ".jpeg", ".png") or not source.is_file():
            raise ValueError(f"请提供本地 PNG 或 JPEG 预览图，检查 {source.name}")
    args.root.mkdir(parents=True, exist_ok=True)
    # On Windows a private temporary directory can exclude the desktop user
    # when the sender runs under a separate sandbox account. Inherit the inbox ACL.
    staged = args.root / (".pending-" + uuid.uuid4().hex)
    staged.mkdir()
    try:
        prepare(args, staged, thread, number)
        if args.parent:
            confirmed(parent, args.revision)
        staged.rename(folder)
    finally:
        if staged.exists():
            shutil.rmtree(staged)
    return dict(id=number, status="ready", count=len(args.images), linked=bool(thread),
                annotated=bool(getattr(args, "notes", None)))


def note_text(data, key, limit=300):
    text = data.get(key) if isinstance(data, dict) else None
    if not isinstance(text, str) or not text.strip() or len(text) > limit:
        raise ValueError(f"设计依据 {key} 须为 1 至 {limit} 字")
    return text.strip()


def snapshot(folder, source, expected=None):
    if source.is_symlink() or not source.is_file() or not 0 < source.stat().st_size <= 16_000_000:
        raise ValueError("无法读取对照图")
    data = source.read_bytes()
    digest = hashlib.sha256(data).hexdigest().upper()
    if expected and expected != digest:
        raise ValueError("图谱版本或图例校验失败")
    if data.startswith(b"\x89PNG\r\n\x1a\n"):
        ext = ".png"
    elif data.startswith(b"\xff\xd8\xff"):
        ext = ".jpg"
    else:
        raise ValueError("对照图需要 PNG 或 JPEG")
    name = digest + ext
    if not (folder / name).exists():
        (folder / name).write_bytes(data)
    return name


def reference(folder, entry):
    key = note_text(entry, "id", 64)
    if not re.fullmatch(r"(?:\d{3}|L\d{2})/[a-z0-9-]+", key, re.ASCII):
        raise ValueError("参考编号格式错误")
    code, item = key.split("/")
    library = ROOT.parent
    if code in ("001", "002"):
        if not re.fullmatch(r"0[1-9]|1[0-2]", item):
            raise ValueError("请核对瑞士或孟菲斯图例编号")
        prefix = "" if code == "001" else "m-"
        record = read(library / (prefix + "data.json"))[int(item)-1]
        asset = library / (("" if code == "001" else "m-ref") + item + ".jpg")
        image = snapshot(folder, asset)
    else:
        base = library / "topics" / code
        version = (base / "current").read_text(encoding="ascii")
        if not re.fullmatch(r"[A-F0-9]{64}", version):
            raise ValueError("图谱专题版本无效")
        raw = (base / (version + ".json")).read_bytes()
        if hashlib.sha256(raw).hexdigest().upper() != version:
            raise ValueError("图谱专题已变化")
        topic = json.loads(raw)
        record = next((w for w in topic["works"] if w["id"] == item), None)
        if topic["id"] != code or not record or not re.fullmatch(r"[A-F0-9]{64}\.(?:jpg|png)", record.get("image", "")):
            raise ValueError("找不到指定图例，请核对专题及作品编号")
        image = snapshot(folder, base / record["image"], record["image"][:64])
    return dict(id=key, use=note_text(entry, "use"), image=image,
                **{k: note_text(record, k, 2048) for k in ("name", "author", "year", "url", "note")})


def rationale(folder, data, directory):
    result = {key: note_text(data, key, limit) for key, limit in
              (("heading", 48), ("reason", 400), ("tradeoff", 300))}
    refs = data.get("refs")
    if not isinstance(refs, list) or len(refs) > 4:
        raise ValueError("refs 需要 0 至 4 件图谱参考，没有引用时请填空数组")
    result["refs"] = [reference(folder, ref) for ref in refs]
    if "compare" in data:
        name = note_text(data, "compare")
        if Path(name).name != name or ":" in name or Path(name).suffix.lower() not in (".png", ".jpg", ".jpeg"):
            raise ValueError("对照图须为说明文件同目录下的图片文件名")
        result["compare"] = snapshot(folder, directory / name)
        result["label"] = note_text(data, "label", 16)
    return result


def prepare(args, folder, thread, number):
    variants = []
    notes = getattr(args, "notes", None)
    if notes:
        if notes.stat().st_size > 256_000:
            raise ValueError("设计说明文件过大")
        descriptions = read(notes)
        if (not isinstance(descriptions, dict) or len(descriptions) != len(args.images)
                or set(descriptions) != {p.name for p in args.images}):
            raise ValueError("设计依据须以预览文件名为键，每份预览恰好对应一份说明")
    for i, source in enumerate(args.images, 1):
        suffix = source.suffix.lower()
        target = folder / f"{i:02d}{suffix}"
        shutil.copyfile(source, target)
        variants.append(dict(file=target.name, title=source.stem,
                             hash=hashlib.sha256(target.read_bytes()).hexdigest().upper()))
        if notes:
            variants[-1]["notes"] = rationale(folder, descriptions[source.name], notes.parent)
    request = dict(id=number, project=args.project, edition=args.edition, variants=variants)
    if args.parent:
        request.update(parent=args.parent, parentRevision=args.revision)
    data = json.dumps(request, ensure_ascii=False, indent=2).encode("utf-8")
    if thread:
        bind(folder, thread, Path.cwd(), data)
    (folder / "request.json").write_bytes(data)


def receive(args):
    folder = batch(args.root, args.id)
    if args.revision:
        if origin_for(folder)["thread"] != current_thread():
            raise ValueError("对话与稿件不符")
        confirmed(folder, args.revision)
    request = read(folder / "request.json")
    expected = [v["hash"] for v in request["variants"]]
    deadline = time.monotonic() + args.seconds
    if args.seconds:
        write(folder / "listening.json", {"until": int(time.time()) + args.seconds})
    try:
        return collect(args, folder, request, expected, deadline)
    finally:
        if args.seconds:
            (folder / "listening.json").unlink(missing_ok=True)


def collect(args, folder, request, expected, deadline):
    while True:
        editing = False
        if (folder / "reply.json").is_file():
            revision = read(folder / "reply.json")["revision"]
            if (folder / "draft.json").is_file():
                editing = read(folder / "draft.json")["revision"] != revision
        if not editing and (folder / "reply.json").is_file():
            reply = confirmed(folder, args.revision or revision)
            choices = reply["choices"]
            if (reply["id"] != args.id or request["id"] != args.id
                    or [c["hash"] for c in choices] != expected):
                raise ValueError("返回结果与原始稿件不匹配")
            for item, choice in zip(request["variants"], choices):
                file = folder / item["file"]
                if (file.parent != folder or file.is_symlink()
                        or hashlib.sha256(file.read_bytes()).hexdigest().upper() != item["hash"]):
                    raise ValueError("原预览已被替换")
                choice["file"] = str(file.resolve())
                if choice["decision"] not in ("keep", "reject", "open"):
                    raise ValueError("无法识别的选择")
                choice["title"] = item["title"]
                if "notes" in item:
                    choice["notes"] = item["notes"]
            write(folder / "received.json", {"revision": reply["revision"]})
            return dict(project=request["project"], edition=request["edition"],
                        status="received", **reply)
        if time.monotonic() >= deadline:
            return dict(id=args.id, status="editing" if editing else
                        "opened" if (folder / "opened.json").exists() else "ready")
        time.sleep(0.4)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, default=ROOT)
    commands = parser.add_subparsers(required=True)
    publish = commands.add_parser("send")
    publish.add_argument("--project")
    publish.add_argument("--parent")
    publish.add_argument("--revision")
    publish.add_argument("--manual", action="store_true", help="只交回本地结果，不自动续接")
    publish.add_argument("--edition", required=True)
    publish.add_argument("--notes", type=Path, help="以预览文件名为键的 UTF-8 设计依据 JSON")
    publish.add_argument("images", nargs="+", type=Path)
    publish.set_defaults(run=send)
    get = commands.add_parser("receive")
    get.add_argument("id")
    get.add_argument("--revision")
    get.add_argument("--seconds", type=int, choices=range(0, 601), metavar="0..600", default=0)
    get.set_defaults(run=receive)
    args = parser.parse_args()
    sys.stdout.reconfigure(encoding="utf-8")
    print(json.dumps(args.run(args), ensure_ascii=False))


if __name__ == "__main__":
    main()
