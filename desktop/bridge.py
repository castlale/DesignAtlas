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
        # Windows readers can hold a short-lived lock on an earlier status.
        for attempt in range(5):
            try:
                os.replace(tmp, path)
                break
            except PermissionError:
                if attempt == 4:
                    raise
                time.sleep(.04)
    finally:
        tmp.unlink(missing_ok=True)


def read(path):
    def unique(pairs):
        values = dict(pairs)
        if len(values) != len(pairs):
            raise ValueError("记录含有重复的字段或文件名")
        return values
    return json.loads(path.read_text(encoding="utf-8-sig"), object_pairs_hook=unique)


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


def feedback(data, limit):
    value = data.get("feedback", "")
    if (not isinstance(value, str) or "\0" in value or
            len(value.encode("utf-16-le")) > 2 * limit):
        raise ValueError("反馈文字无效或过长")
    return value


def intent(reply):
    action = reply.get("intent", "revise")
    if action == "revise" and all(c["decision"] == "reject" for c in reply["choices"]):
        return "explore"
    return action


def confirmed(folder, revision):
    reply = read(folder / "reply.json")
    if (not re.fullmatch("[0-9a-f]{32}", revision)
            or reply["revision"] != revision or reply["id"] != folder.name
            or read(folder / "draft.json") != reply):
        raise ValueError("已改选，请等待最新确认")
    choices = reply["choices"]
    if not isinstance(choices, list) or not 1 <= len(choices) <= 12:
        raise ValueError("确认结果缺少选稿")
    action = reply.get("intent", "revise")
    if action not in ("revise", "explore", "discuss", "finalize"):
        raise ValueError("无法识别的提交意图")
    has_text = bool(feedback(reply, 4000).strip())
    for choice in choices:
        if (not isinstance(choice, dict) or choice.get("decision") not in ("keep", "reject", "open")
                or not isinstance(choice.get("marks"), list)
                or (choice["decision"] == "reject" and choice["marks"])):
            raise ValueError("选稿状态与局部标记不符")
        has_text = bool(feedback(choice, 2000).strip()) or has_text
        for mark in choice["marks"]:
            if not isinstance(mark, dict) or mark.get("kind") not in ("keep", "change"):
                raise ValueError("无法识别的局部标记")
            feedback(mark, 1000)
            x, y, w, h = (mark.get(k) for k in ("x", "y", "w", "h"))
            if (not all(type(n) in (int, float) and 0 <= n <= 1
                        for n in (x, y, w, h))
                    or not w or not h or x+w > 1.00001 or y+h > 1.00001):
                raise ValueError("局部标记超出预览范围")
    kept = any(c["decision"] == "keep" for c in choices)
    if action == "explore" and kept:
        raise ValueError("重新探索前请取消已选整稿，保留细节可用框选")
    if action == "finalize" and (not kept or any(
            m["kind"] == "change" for c in choices for m in c["marks"])):
        raise ValueError("定稿需要明确选中稿件，并处理所有待修改区域")
    if action == "revise" and not has_text and all(
            c["decision"] == "open" and not c["marks"] for c in choices):
        raise ValueError("请填写反馈、选择稿件或标记局部")
    return reply


def receipt(reply):
    data = json.dumps(reply, sort_keys=True, separators=(",", ":")).encode()
    return dict(revision=reply["revision"], digest=hashlib.sha256(data).hexdigest())


def check_parent(parent, revision, thread):
    if origin_for(parent)["thread"] != thread:
        raise ValueError("无法跨对话回稿")
    reply = confirmed(parent, revision)
    if intent(reply) in ("discuss", "finalize"):
        raise ValueError("此轮只讨论或定稿，不能自动回稿")
    ack = parent / "received.json"
    if not ack.is_file() or read(ack) != receipt(reply):
        raise ValueError("请先在原对话用 receive 领取本次确认，再回稿")
    request = read(parent / "request.json")
    check_previews(parent, request, reply)
    return request["project"]


def send(args):
    if not 1 <= len(args.images) <= 12:
        raise ValueError("一次评审需要 1 至 12 张预览图")
    thread = None if args.manual else current_thread()
    number = uuid.uuid4().hex
    if args.parent or args.revision:
        if not args.parent or not args.revision or not thread:
            raise ValueError("下一版需要原对话、轮次和修订号")
        parent = batch(args.root, args.parent)
        args.project = check_parent(parent, args.revision, thread)
        number = uuid.uuid5(uuid.UUID(args.parent), args.revision).hex
        if (args.root / number / "request.json").exists():
            return dict(id=number, status="already_sent")
    if not thread and not args.manual:
        raise ValueError("缺少原对话，请在原项目对话送稿或明确使用 --manual")
    if not getattr(args, "notes", None):
        raise ValueError("每张预览都需要设计依据，请提供 --notes")
    if not args.project or not args.project.strip() or not args.edition.strip():
        raise ValueError("请核对项目和轮次名称，首次送稿需要 --project")
    folder = args.root / number
    for source in args.images:
        if (source.suffix.lower() not in (".jpg", ".jpeg", ".png")
                or source.is_symlink() or not source.is_file()):
            raise ValueError(f"请提供本地 PNG 或 JPEG 预览图，检查 {source.name}")
    args.root.mkdir(parents=True, exist_ok=True)
    # On Windows a private temporary directory can exclude the desktop user
    # when the sender runs under a separate sandbox account. Inherit the inbox ACL.
    staged = args.root / (".pending-" + uuid.uuid4().hex)
    staged.mkdir()
    try:
        prepare(args, staged, thread, number)
        if args.parent:
            check_parent(parent, args.revision, thread)
        staged.rename(folder)
    finally:
        if staged.exists():
            shutil.rmtree(staged)
    return dict(id=number, status="ready", count=len(args.images), linked=bool(thread),
                annotated=True)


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
    notes = args.notes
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
        with target.open("rb") as stream:
            if not stream.read(8).startswith(b"\x89PNG\r\n\x1a\n" if suffix == ".png" else b"\xff\xd8\xff"):
                raise ValueError("预览内容与 PNG 或 JPEG 扩展名不符")
        variants.append(dict(file=target.name, title=source.stem,
                             hash=hashlib.sha256(target.read_bytes()).hexdigest().upper()))
        variants[-1]["notes"] = rationale(folder, descriptions[source.name], notes.parent)
    request = dict(id=number, project=args.project, edition=args.edition, variants=variants)
    request["linked"] = bool(thread)
    if args.parent:
        request.update(parent=args.parent, parentRevision=args.revision)
    data = json.dumps(request, ensure_ascii=False, indent=2).encode("utf-8")
    if thread:
        bind(folder, thread, Path.cwd(), data)
    (folder / "request.json").write_bytes(data)


def receive(args):
    folder = batch(args.root, args.id)
    request = read(folder / "request.json")
    if not args.revision and (request.get("linked") or (folder / "origin.json").exists()):
        raise ValueError("已绑定的轮次须提供 --revision 并由原对话领取")
    if args.revision:
        if origin_for(folder)["thread"] != current_thread():
            raise ValueError("对话与稿件不符")
        confirmed(folder, args.revision)
    deadline = time.monotonic() + args.seconds
    if args.seconds:
        write(folder / "listening.json", {"until": int(time.time()) + args.seconds})
    try:
        return collect(args, folder, request, deadline)
    finally:
        if args.seconds:
            (folder / "listening.json").unlink(missing_ok=True)


def check_previews(folder, request, reply):
    if (request["id"] != folder.name or
            [c["hash"] for c in reply["choices"]] != [v["hash"] for v in request["variants"]]):
        raise ValueError("返回结果与原始稿件不匹配")
    for item in request["variants"]:
        file = folder / item["file"]
        if (file.parent != folder or file.is_symlink()
                or hashlib.sha256(file.read_bytes()).hexdigest().upper() != item["hash"]):
            raise ValueError("原预览已被替换")


def collect(args, folder, request, deadline):
    while True:
        editing = False
        has_reply = (folder / "reply.json").is_file()
        if has_reply:
            revision = read(folder / "reply.json")["revision"]
            if (folder / "draft.json").is_file():
                editing = read(folder / "draft.json")["revision"] != revision
        if has_reply and not editing:
            reply = confirmed(folder, args.revision or revision)
            check_previews(folder, request, reply)
            choices = []
            for item, original in zip(request["variants"], reply["choices"]):
                choice = {k: original[k] for k in ("hash", "decision", "marks")}
                choice["feedback"] = feedback(original, 2000)
                choice["file"] = str((folder / item["file"]).resolve())
                choice["title"] = item["title"]
                if "notes" in item:
                    choice["notes"] = item["notes"]
                choices.append(choice)
            if (args.revision and origin_for(folder)["thread"] != current_thread()
                    or request != read(folder / "request.json")
                    or receipt(confirmed(folder, revision)) != receipt(reply)):
                raise ValueError("确认或稿件已变化，请重新领取")
            write(folder / "received.json", receipt(reply))
            return dict(id=args.id, revision=revision, choices=choices,
                        intent=intent(reply), feedback=feedback(reply, 4000),
                        project=request["project"], edition=request["edition"], status="received")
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
    try:
        result = args.run(args)
    except (OSError, ValueError, KeyError, TypeError, IndexError) as error:
        parser.error(str(error))
    print(json.dumps(result, ensure_ascii=False))


if __name__ == "__main__":
    main()
