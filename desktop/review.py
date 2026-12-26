"""Opt-in Atlas reviews. SQLite owns decisions; state.json is a read-only projection."""
import argparse
from contextlib import contextmanager
from datetime import UTC, datetime
import hashlib
import json
from pathlib import Path
import re
import shutil
import sqlite3
import sys
import uuid

import bridge as v1


ROOT = v1.ROOT.parent / "reviews-v2"
PENDING = {"submitted", "queued", "failed", "unknown"}
INTENTS = ("revise", "explore", "discuss", "finalize")


def need(condition, message):
    if not condition:
        raise ValueError(message)


def ident(key):
    need(isinstance(key, str) and re.fullmatch("[0-9a-f]{32}", key), "请使用 32 位小写十六进制编号")
    return key


def encode(value):
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(",", ":"), allow_nan=False)


def thread():
    result = v1.current_thread()
    need(result, "请回到原项目对话操作")
    return result


def geometry(box):
    x, y, w, h = (box[k] for k in ("x", "y", "w", "h"))
    need(all(type(n) in (int, float) and 0 <= n <= 1 for n in (x, y, w, h))
         and w and h and x+w <= 1.00001 and y+h <= 1.00001, "局部超出画面")
    return x, y, x+w, y+h


def mark_page(mark, image):
    x, y, r, b = geometry(mark)
    if not image.get("pages"):
        return None
    for page in image["pages"]:
        a, c, d, e = geometry(page)
        if x >= a-.00001 and y >= c-.00001 and r <= d+.00001 and b <= e+.00001:
            return dict(page=page["page"], x=(x-a)/(d-a), y=(y-c)/(e-c), w=(r-x)/(d-a), h=(b-y)/(e-c))
    raise ValueError("请在一页内框选，跨页请拆开，空白位置不能批注")


def describe(request, groups, manifest):
    images = request["variants"]
    if groups is None:
        groups = [str(i+1) if request["kind"] == "options" else "1" for i in range(len(images))]
    need(isinstance(groups, list) and len(groups) == len(images)
         and all(isinstance(g, str) and 0 < len(g.strip()) <= 80 and g == g.strip() and "\0" not in g
                 for g in groups), "请为每张预览指定方案")
    need(request["kind"] == "options" or len(set(groups)) == 1, "整稿只能对应一套方案")
    for image, group in zip(images, groups):
        image["group"] = group
    if manifest is None:
        need(request["kind"] != "deck", "整份 PPT 需要版本和页码清单")
        return
    need(request["kind"] == "deck" and manifest["source"] == "ppt"
         and re.fullmatch("[0-9a-fA-F]{64}", manifest["artifact"]), "请核对 PPT 文件摘要")
    pages = manifest["pages"]
    need(isinstance(pages, list) and len(pages) == len(images), "预览与页面映射不匹配")
    number = 0
    for image, items in zip(images, pages):
        need(isinstance(items, list) and items, "每张预览至少对应一页")
        previous = []
        image["pages"] = []
        for page in items:
            number += 1
            need(type(page["page"]) is int and page["page"] == number, "页码应从 1 开始连续排列")
            x, y, r, b = geometry(page)
            need(all(r <= a+1e-8 or b <= c+1e-8 or x >= d-1e-8 or y >= e-1e-8
                     for a, c, d, e in previous), "页面范围重叠")
            previous.append((x, y, r, b))
            image["pages"].append({k: page[k] for k in ("page", "x", "y", "w", "h")})
    request.update(source="ppt", artifact=manifest["artifact"])


def validate(request, reply):
    ident(reply["revision"])
    intent = reply["intent"]
    choices = reply["choices"]
    need(reply["id"] == request["id"] and intent in INTENTS, "请核对目标与下一步动作")
    need(isinstance(choices, list) and len(choices) == len(request["variants"]), "稿件数量与意见不符")
    feedback = v1.feedback(reply, 4000)
    content = bool(feedback.strip())
    clean = []
    decisions = {}
    changed = False
    for choice, image in zip(choices, request["variants"]):
        decision = choice["decision"]
        need(choice["hash"] == image["hash"] and decision in ("keep", "reject", "open")
             and isinstance(choice["marks"], list), "反馈与预览版本不符")
        need(decisions.setdefault(image["group"], decision) == decision, "同组页面选择须一致")
        comment = v1.feedback(choice, 2000)
        marks = []
        for mark in choice["marks"]:
            need(mark["kind"] in ("keep", "change"), "框选类型无效")
            mark_page(mark, image)
            changed |= mark["kind"] == "change"
            marks.append(dict(kind=mark["kind"], x=mark["x"], y=mark["y"], w=mark["w"], h=mark["h"],
                              feedback=v1.feedback(mark, 1000)))
        clean.append(dict(hash=image["hash"], decision=decision, feedback=comment, marks=marks))
        content |= decision != "open" or bool(comment.strip()) or bool(marks)
    kept = "keep" in decisions.values()
    need(intent != "explore" or not kept, "重新探索前请取消整稿选择，可框选保留细节")
    need(intent != "finalize" or kept and not changed, "定稿需要明确选中稿件，且没有待修改区域")
    need(intent != "revise" or content, "请填写意见、选择方案或框选局部")
    return dict(id=reply["id"], revision=reply["revision"], intent=intent, feedback=feedback, choices=clean)


# Keep immutable decisions separate from the current head and per-revision execution rights.
@contextmanager
def transaction(root, create=False):
    path = root / "reviews.sqlite3"
    need(create or path.is_file(), "当前选稿库未登记此稿")
    need(not path.is_symlink(), "选稿库路径异常")
    db = sqlite3.connect(path, timeout=5, isolation_level=None)
    db.row_factory = sqlite3.Row
    try:
        db.execute("BEGIN IMMEDIATE")
        if create:
            db.execute("""CREATE TABLE IF NOT EXISTS rounds(
                id TEXT PRIMARY KEY, work TEXT NOT NULL, project TEXT NOT NULL, origin TEXT NOT NULL,
                revision TEXT, phase TEXT NOT NULL DEFAULT 'open', result TEXT)""")
            db.execute("""CREATE TABLE IF NOT EXISTS submissions(
                id TEXT NOT NULL, revision TEXT NOT NULL, base TEXT, channel TEXT NOT NULL,
                reply TEXT NOT NULL, digest TEXT NOT NULL, competing INTEGER NOT NULL, PRIMARY KEY(id,revision))""")
            db.execute("""CREATE TABLE IF NOT EXISTS executions(
                id TEXT NOT NULL, revision TEXT NOT NULL, owner TEXT NOT NULL, digest TEXT NOT NULL,
                PRIMARY KEY(id,revision))""")
        # Existing v2 stores start with no observations. Never infer past times.
        db.execute("""CREATE TABLE IF NOT EXISTS phase_times(
            id TEXT NOT NULL, revision TEXT NOT NULL, phase TEXT NOT NULL,
            first_at TEXT NOT NULL, last_at TEXT NOT NULL, PRIMARY KEY(id,revision,phase)) WITHOUT ROWID""")
        yield db
        db.commit()
    finally:
        db.close()


def one(db, sql, *args):
    return db.execute(sql, args).fetchone()


def utc_now():
    return datetime.now(UTC).isoformat(timespec="milliseconds").replace("+00:00", "Z")


def transition(db, row, phase, *, revision=None, result=...):
    revision = revision or row["revision"]
    if row["phase"] == phase and row["revision"] == revision:
        return
    if result is ...:
        result = row["result"]
    db.execute("UPDATE rounds SET phase=?,revision=?,result=? WHERE id=?",
               (phase, revision, result, row["id"]))
    now = utc_now()
    # A real retry can return to submitted. Preserve its original clock for
    # latency measurements and use the latest transition for the desktop.
    db.execute("""INSERT INTO phase_times VALUES(?,?,?,?,?)
        ON CONFLICT(id,revision,phase) DO UPDATE SET last_at=excluded.last_at""",
        (row["id"], revision, phase, now, now))


def head(db, key, origin):
    row = one(db, """SELECT r.*,s.reply,s.digest,s.channel FROM rounds r LEFT JOIN submissions s
                     ON r.id=s.id AND r.revision=s.revision WHERE r.id=?""", key)
    need(row and row["origin"] == encode(origin), "原始稿件或会话绑定已变化")
    if row["revision"]:
        data = json.loads(row["reply"])
        need(data["revision"] == row["revision"] and v1.receipt(data)["digest"] == row["digest"],
             "当前决定与修订摘要不符")
    return row


def load(root, key, actor=None, previews=True):
    folder = root / ident(key)
    need(not folder.is_symlink() and not folder.is_junction(), "轮次路径异常")
    origin = v1.origin_for(folder)
    need(actor is None or origin["thread"] == actor, "只能在原对话处理这份稿件")
    raw = (folder / "request.json").read_bytes()
    need(hashlib.sha256(raw).hexdigest() == origin["digest"], "原预览已变化")
    request = json.loads(raw)
    need(request["id"] == key and request["protocol"] == 2, "目标不是新版评审")
    if previews:
        v1.check_previews(folder, request, {"choices": request["variants"]})
    return origin, request


def status(root, id, *, actor=None, history=False):
    origin, request = load(root, id, actor, previews=False)
    # Re-read the committed state under a fresh short write lock. A delayed
    # projector cannot roll back another writer or expose an uncommitted head.
    with transaction(root) as db:
        row = head(db, id, origin)
        data = {k: row[k] for k in ("id", "phase", "revision", "digest", "channel", "work")}
        times = one(db, """SELECT max(CASE WHEN phase=? THEN last_at END) AS updatedAt,
                            max(CASE WHEN phase='claimed' THEN first_at END) AS claimedAt
                           FROM phase_times WHERE id=? AND revision=?""", row["phase"], id, row["revision"])
        data.update(times)
        data.update(source=request["source"], artifact=request.get("artifact"),
                    conflict=row["phase"] == "conflict",
                    reply=json.loads(row["reply"]) if row["reply"] else None,
                    result=json.loads(row["result"]) if row["result"] else None)
        if data["conflict"]:
            alternate = one(db, """SELECT reply,channel,digest FROM submissions
                WHERE id=? AND competing=1 ORDER BY rowid DESC LIMIT 1""", id)
            data["alternate"] = json.loads(alternate["reply"])
            need(v1.receipt(data["alternate"])["digest"] == alternate["digest"], "备选意见与修订摘要不符")
            data["alternateChannel"] = alternate["channel"]
        path = root / id / "state.json"
        try:
            unchanged = v1.read(path) == data
        except (FileNotFoundError, ValueError):
            unchanged = False
        if not unchanged:
            v1.write(path, data)
        if history:
            # Only the original conversation may request the historical ledger.
            # It is never copied into the per-round projection or used as a claim.
            need(actor, "请在原对话核对历史记录")
            records = []
            for item in db.execute("SELECT * FROM submissions WHERE id=? ORDER BY rowid", (id,)):
                entry = dict(revision=item["revision"], channel=item["channel"], base=item["base"],
                             competing=bool(item["competing"]), reply=json.loads(item["reply"]))
                if item["revision"] == row["revision"]:
                    entry.update(phase=row["phase"], result=data["result"])
                elif not item["competing"]:
                    past = one(db, "SELECT phase,result FROM previous_heads WHERE id=? AND revision=?",
                               id, item["revision"])
                    if past:
                        entry.update(phase=past["phase"], result=json.loads(past["result"]) if past["result"] else None)
                records.append(entry)
            data["history"] = records
        return data


def check_delivery(root, id, revision, thread):
    ident(revision)
    need(thread, "原对话不存在")
    origin, request = load(root, id, thread)
    with transaction(root) as db:
        row = head(db, id, origin)
        need(row["revision"] == revision and row["channel"] == "atlas" and row["phase"] in PENDING,
             "该决定已变化或无需再次投递")
        reply = json.loads(row["reply"])
        need(validate(request, reply) == reply, "请重新核实提交的内容")
        return origin, request, reply


def set_transport(root, id, revision, phase):
    origin, _ = load(root, id, previews=False)
    allowed = {"submitted": {"queued", "failed", "unknown"},
               "failed": {"submitted", "queued", "unknown"}, "queued": {"unknown"}}
    with transaction(root) as db:
        row = head(db, id, origin)
        if (row["revision"] != revision or row["channel"] != "atlas"
                or phase not in allowed.get(row["phase"], set())):
            return False
        transition(db, row, phase)
    status(root, id)
    return True


def check_owner(db, row, revision, token):
    need(row["revision"] == ident(revision), "该决定已被替代")
    owner = one(db, "SELECT owner,digest FROM executions WHERE id=? AND revision=?", row["id"], revision)
    need(owner and owner["owner"] == ident(token) and owner["digest"] == row["digest"],
         "本次没有执行权，请勿重复开工")


def send(args):
    key, actor = ident(args.key), thread()
    root = args.root
    folder = root / key
    if args.parent:
        origin, prior = load(root, args.parent, actor)
        args.project = args.project or prior["project"]
        args.work = args.work or prior["work"]
        need(key != args.parent and args.project == prior["project"] and args.work == prior["work"],
             "请核对回稿的作品和项目")
    else:
        need(not args.revision and not args.claim, "回稿需提供父轮次")
    work = ident(args.work or key)
    for name in ("project", "edition", "question"):
        setattr(args, name, v1.note_text(vars(args), name, 400))
    need(1 <= len(args.images) <= 12, "一次送入 1 至 12 张预览")
    for image in args.images:
        need(image.is_file() and not image.is_symlink() and image.suffix.lower() in (".jpg", ".jpeg", ".png"),
             "只接受本机 PNG、JPEG 预览")
    groups = None
    if args.groups:
        groups = json.loads(args.groups) if args.groups.lstrip().startswith("[") else v1.read(Path(args.groups))
    root.mkdir(parents=True, exist_ok=True)
    stage = root / (".pending-" + uuid.uuid4().hex)
    stage.mkdir()
    try:
        v1.prepare(args, stage, None, key)
        request = v1.read(stage / "request.json")
        request.update(protocol=2, work=work, question=args.question, kind=args.kind,
                       source="general", linked=True)
        describe(request, groups, v1.read(args.manifest) if args.manifest else None)
        v1.write(stage / "request.json", request)
        v1.bind(stage, actor, Path.cwd(), (stage / "request.json").read_bytes())
        binding = v1.origin_for(stage)
        # Stage expensive work before the lock. Revalidate the producer in the
        # same transaction that records the new round and links it to its parent.
        with transaction(root, create=True) as db:
            existing = one(db, "SELECT * FROM rounds WHERE id=?", key)
            if existing:
                need(existing["origin"] == encode(binding), "该编号已对应不同稿件或对话，不可复用")
            related = one(db, "SELECT * FROM rounds WHERE work=? LIMIT 1", work)
            if related:
                need(json.loads(related["origin"])["thread"] == actor and related["project"] == args.project,
                     "作品编号属于另一项目或对话")
            if args.parent:
                row = head(db, args.parent, origin)
                check_owner(db, row, args.revision, args.claim)
                need(prior["source"] == request["source"] and
                     json.loads(row["reply"])["intent"] in ("revise", "explore"), "该提交不允许回稿")
                if existing:
                    need(row["phase"] == "review" and json.loads(row["result"])["id"] == key,
                         "父稿已变化")
                else:
                    need(row["phase"] == "running", "请先领取并开始处理，已结束任务不能重复回稿")
                    transition(db, row, "review", result=encode(dict(id=key, edition=args.edition)))
            if not existing:
                db.execute("INSERT INTO rounds(id,work,project,origin) VALUES(?,?,?,?)",
                           (key, work, args.project, encode(binding)))
            if folder.exists():
                # A crash between rename and commit can leave an identical
                # unregistered directory. Never import edited or legacy state.
                need(existing or not (folder / "state.json").exists(), "旧记录未登记，请先核对")
                need(v1.origin_for(folder) == binding, "已存在其他版本，请核对原编号")
            else:
                need(not existing, "原轮次文件缺失，请恢复后核对")
                stage.rename(folder)
    finally:
        if stage.exists():
            shutil.rmtree(stage)
    load(root, key, actor)
    status(root, key)
    if args.parent:
        status(root, args.parent)
    return dict(status="ready", id=key, work=work, linked=True, annotated=True, count=len(args.images))


def submitted_input(args, request):
    if not args.intent:
        need(not args.revision and not args.select and not args.feedback, "命令行提交请指定 --intent")
        return validate(request, json.load(sys.stdin))
    need(args.channel == "chat", "桌面提交请传入完整反馈")
    images = request["variants"]
    selected = set()
    if args.select:
        indexes = set()
        for text in args.select.split(","):
            need(text.isdigit() and 1 <= int(text) <= len(images), "请核对选择序号")
            indexes.add(int(text))
            selected.add(images[int(text)-1]["group"])
        if args.intent == "finalize" and request["kind"] in ("single", "deck"):
            need(len(indexes) == len(images), "部分预览不能代表整份定稿")
    elif args.intent == "finalize" and request["kind"] in ("single", "deck"):
        selected.add(images[0]["group"])
    choices = [dict(hash=image["hash"], decision="keep" if image["group"] in selected else "open",
                    marks=[]) for image in images]
    return validate(request, dict(id=args.id, revision=args.revision or uuid.uuid4().hex,
                                  intent=args.intent, feedback=args.feedback, choices=choices))


def submit(args):
    origin, request = load(args.root, args.id, thread() if args.channel == "chat" else None)
    if args.base is not None:
        ident(args.base)
    reply = submitted_input(args, request)
    revision = reply["revision"]
    digest = v1.receipt(reply)["digest"]
    fresh = conflict = False
    with transaction(args.root) as db:
        row = head(db, args.id, origin)
        # Retain the second entry point's retry key too. Replaying it after a
        # later edit must not reopen a conflict or replace the user's new work.
        db.execute("""CREATE TABLE IF NOT EXISTS duplicate_keys(
            id TEXT, revision TEXT, digest TEXT, original TEXT, PRIMARY KEY(id,revision))""")
        alias = one(db, "SELECT * FROM duplicate_keys WHERE id=? AND revision=?", args.id, revision)
        if alias:
            need(alias["digest"] == digest, "修订号已用于不同提交")
            need(alias["original"] == row["revision"] and row["phase"] not in ("conflict", "withdrawn"),
                 "旧提交不再生效，请查看最新状态")
            revision = alias["original"]
            digest = row["digest"]
        prior = one(db, "SELECT * FROM submissions WHERE id=? AND revision=?", args.id, revision)
        if prior:
            need(prior["digest"] == digest, "修订号已用于不同提交")
            need(revision == row["revision"] and row["phase"] not in ("conflict", "withdrawn"),
                 "旧提交不再生效，请查看最新状态")
        elif (row["revision"] and row["phase"] not in ("conflict", "withdrawn")
              and dict(reply, revision=row["revision"]) == json.loads(row["reply"])):
            db.execute("INSERT INTO duplicate_keys VALUES(?,?,?,?)", (args.id, revision, digest, row["revision"]))
            revision = row["revision"]
        else:
            conflict = row["revision"] != args.base
            need(row["revision"] or not args.base, "尚无对应的上次提交")
            if conflict and row["phase"] == "conflict":
                need(dict(reply, revision=row["revision"]) != json.loads(row["reply"]),
                     "请先核对冲突，再基于最新修订提交")
            db.execute("INSERT INTO submissions VALUES(?,?,?,?,?,?,?)",
                       (args.id, revision, args.base, args.channel, encode(reply), digest, int(conflict)))
            if conflict:
                transition(db, row, "conflict")
            else:
                if row["revision"]:
                    # A new decision on the original version can create a sibling
                    # result. Preserve the old link without letting it advance us.
                    db.execute("""CREATE TABLE IF NOT EXISTS previous_heads(
                        id TEXT, revision TEXT, phase TEXT, result TEXT, PRIMARY KEY(id,revision))""")
                    db.execute("INSERT INTO previous_heads VALUES(?,?,?,?)",
                               (args.id, row["revision"], row["phase"], row["result"]))
                transition(db, row, "submitted", revision=revision, result=None)
                fresh = True
    state = status(args.root, args.id)
    need(not conflict and state["revision"] == revision and not state["conflict"],
         "有不同决定，已保留双方内容。请核对并基于最新修订重新提交")
    return dict(status="submitted", id=args.id, revision=revision, phase=state["phase"],
                channel=state["channel"], wake=fresh and args.channel == "atlas" and state["phase"] == "submitted")


def withdraw(args):
    origin, _ = load(args.root, args.id, thread() if args.channel == "chat" else None, previews=False)
    with transaction(args.root) as db:
        row = head(db, args.id, origin)
        need(row["revision"] == ident(args.revision) and row["phase"] in PENDING | {
            "claimed", "running", "withdrawn", "conflict"}, "此修订已被替代或处理完毕")
        transition(db, row, "withdrawn")
    status(args.root, args.id)
    return dict(id=args.id, revision=args.revision, status="withdrawn")


def receive(args):
    origin, request = load(args.root, args.id, thread())
    token = ident(args.claim)
    with transaction(args.root) as db:
        row = head(db, args.id, origin)
        need(row["revision"] == ident(args.revision), "请核对最新提交修订")
        reply = json.loads(row["reply"])
        need(validate(request, reply) == reply, "反馈记录已变化")
        if row["phase"] in PENDING:
            db.execute("INSERT INTO executions VALUES(?,?,?,?)", (args.id, args.revision, token, row["digest"]))
            transition(db, row, "claimed")
        else:
            need(row["phase"] in ("claimed", "running"), "此任务有冲突、已撤回或已结束")
            check_owner(db, row, args.revision, token)
    state = status(args.root, args.id)
    need(state["revision"] == args.revision and state["phase"] in ("claimed", "running"), "该决定已变化")
    for image, choice in zip(request["variants"], reply["choices"]):
        choice.update(image)
        choice["file"] = str((args.root / args.id / image["file"]).resolve())
        for mark in choice["marks"]:
            location = mark_page(mark, image)
            if location:
                mark["pageRect"] = location
    result = {k: request[k] for k in ("project", "edition", "kind", "question", "work", "source", "artifact")
              if k in request}
    return dict(result, **reply, status="received", claim=token, channel=row["channel"], digest=row["digest"])


def action(args):
    origin, request = load(args.root, args.id, thread())
    phase = args.outcome if args.command == "finish" else "running"
    result = None
    if phase == "delivered":
        need(args.file, "请用 --file 指定已核验的本地成品")
        need(request["source"] != "ppt" or args.file.suffix.lower() == ".pptx", "缺少 PPT 成品")
    if phase in ("done", "delivered") and args.file:
        need(args.file.is_file() and not args.file.is_symlink() and args.file.stat().st_size, "请提供实际产物")
        with args.file.open("rb") as stream:
            digest = hashlib.file_digest(stream, "sha256").hexdigest()
        if phase == "delivered" and request["source"] == "ppt":
            need(digest.lower() == request["artifact"].lower(), "成品与批准的 PPT 版本不一致")
        result = encode(dict(id=None, edition=request["edition"], file=str(args.file.resolve()), digest=digest))
    with transaction(args.root) as db:
        row = head(db, args.id, origin)
        check_owner(db, row, args.revision, args.claim)
        if phase != "running":
            finalized = json.loads(row["reply"])["intent"] == "finalize"
            need((phase == "delivered") == finalized, "正式定稿与普通处理结果不能混用")
        if row["phase"] == phase:
            need(result == row["result"], "不能用另一份结果重复提交")
        else:
            need(row["phase"] == ("claimed" if phase == "running" else "running"),
                 "已撤回、存在冲突或未按顺序开始任务")
            transition(db, row, phase, result=result)
    status(args.root, args.id)
    return dict(status=phase, id=args.id, revision=args.revision, result=json.loads(result) if result else None)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument("--root", type=Path, default=ROOT)
    commands = parser.add_subparsers(required=True, dest="command")
    push = commands.add_parser("send", allow_abbrev=False)
    for option in ("key", "question", "edition"):
        push.add_argument("--" + option, required=True)
    for option in ("project", "groups", "parent", "revision", "claim", "work"):
        push.add_argument("--" + option)
    push.add_argument("--kind", choices=("options", "deck", "single"), required=True)
    push.add_argument("--notes", type=Path, required=True)
    push.add_argument("--manifest", type=Path)
    push.add_argument("images", type=Path, nargs="+")
    push.set_defaults(run=send)
    for name, run in (("submit", submit), ("withdraw", withdraw),
                      ("status", lambda a: status(a.root, a.id, actor=thread(), history=a.history)),
                      ("receive", receive), ("start", action), ("finish", action)):
        cmd = commands.add_parser(name, allow_abbrev=False)
        cmd.set_defaults(run=run)
        cmd.add_argument("id")
        if name == "status":
            cmd.add_argument("--history", action="store_true")
        if name in ("submit", "withdraw"):
            cmd.add_argument("--channel", choices=("atlas", "chat"), required=True)
        if name == "submit":
            cmd.add_argument("--base")
            cmd.add_argument("--intent", choices=INTENTS)
            cmd.add_argument("--feedback", default="")
            cmd.add_argument("--select")
            cmd.add_argument("--revision")
        if name in ("receive", "start", "finish", "withdraw"):
            cmd.add_argument("--revision", required=True)
        if name in ("receive", "start", "finish"):
            cmd.add_argument("--claim", required=True)
        if name == "finish":
            cmd.add_argument("--outcome", choices=("done", "delivered"), required=True)
            cmd.add_argument("--file", type=Path)
    args = parser.parse_args(argv)
    try:
        args.root = args.root.resolve()
        print(encode(args.run(args)))
        return 0
    except (OSError, ValueError, KeyError, TypeError, IndexError, AttributeError, sqlite3.Error) as error:
        print(encode(dict(status="error", error=str(error))))
        print(str(error), file=sys.stderr)
        return 1


if __name__ == "__main__":
    for stream in (sys.stdin, sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8")
    raise SystemExit(main())
