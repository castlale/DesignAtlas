"""Prepare a fresh, disconnected --check-review fixture. Requires Pillow."""
import argparse
import hashlib
import json
import math
import os
from pathlib import Path
import subprocess
import sys
from uuid import uuid4

from PIL import Image, ImageDraw, ImageFont


def card(label, number, alternate=False):
    dark, light, signal = ("#1A3444", "#EEF2E7", "#E9B678")
    bg, ink = (dark, light) if alternate else (light, dark)
    image = Image.new("RGB", (1120, 630), bg)
    paint = ImageDraw.Draw(image)
    # Distinct serial numbers make wrong sheet/group selections visible.
    for n in range(14):
        points = [(x, 414+n*13+60*math.sin(x/176.0+number*.32+n*.06)) for x in range(0,1121,4)]
        paint.line(points, fill=ink, width=3)
    paint.ellipse((774,67,977,270), fill=signal)
    font = Path(os.environ["WINDIR"]) / "Fonts" / "msyhbd.ttc"
    paint.text((54,54), "潮汐观察", fill=ink, font=ImageFont.truetype(font, size=78))
    paint.text((61,192), f"{label}     /     {number:02}", fill=ink, font=ImageFont.truetype(font, size=34))
    return image


def generate(output, script, voice=None):
    if output.exists() and any(output.iterdir()):
        raise ValueError("Use a fresh, empty check directory.")
    output.mkdir(parents=True, exist_ok=True)
    root = output/"reviews-v2"
    (output/"bridge").mkdir()
    samples = output/"inputs"
    samples.mkdir()
    thread = "00000000-0000-4000-8000-000000000001"
    other = "00000000-0000-4000-8000-000000000002"
    env = dict(os.environ, CODEX_THREAD_ID=thread)
    data = {"fixture":"review-ui-v2", "voice":str(voice) if voice else ""}
    if not script.is_file() or script.name != "review.py":
        raise ValueError("Expected isolated review.py")

    def cli(*args, sender=thread, reject=False):
        cmd = [sys.executable, "-B", "-X", "utf8", str(script), "--root", str(root), *map(str,args)]
        result = subprocess.run(cmd, cwd=output, env=dict(env,CODEX_THREAD_ID=sender), timeout=18,
                                input="", capture_output=True, encoding="utf-8")
        if (result.returncode == 0) == reject:
            raise RuntimeError((args[0],result.returncode,result.stderr,result.stdout))
        if not reject:
            return json.loads(result.stdout)

    def write(file, obj):
        path = samples/file
        path.write_text(json.dumps(obj, ensure_ascii=False), encoding="utf-8")
        return path

    work = uuid4().hex

    def send(name, title, kind="single", linked=False, sender=thread, parent=()):
        key = data[name] = uuid4().hex
        images, notes, pages = [], {}, []
        groups = ["A"]*3 + ["B"]*3 if kind=="options" else ["A"]*(11 if kind=="deck" else 1)
        for i,group in enumerate(groups):
            if kind == "deck":
                ranges = []
                image = Image.new("RGB", (2240,630), "#999999")
                for j in range(min(2,21-i*2)):
                    page = i*2+j+1
                    image.paste(card("工作坊",page,j==1),(j*1120,0))
                    ranges.append(dict(page=page,x=j*.5,y=0,w=.5,h=1))
                pages.append(ranges)
                filename = f"pages-{2*i+1:02}-{min(21,2*i+2):02}.png"
            else:
                image = card("方案 "+group,i%3+1,group=="B" or name=="previous")
                filename = f"{group}-{i%3+1:02}.png"
            path = samples/filename
            image.save(path)
            images.append(path)
            notes[filename] = dict(heading="观察封面与页序",reason="固定潮线与标题位置，用明暗区分两个方案，页码用于核对批注。",tradeoff="深底突出光点，浅底方便阅读。",refs=[])
        extra = ["--work",work,*parent] if linked else []
        if kind == "options":
            extra += ["--groups", write("groups.json",groups)]
        if kind == "deck":
            manifest = dict(source="ppt", artifact=hashlib.sha256(b"synthetic-deck").hexdigest(),pages=pages)
            extra += ["--manifest",write("sheet.json",manifest)]
        sent=cli("send","--key",key,"--project","海岸工作坊","--edition",title,
                 "--question","是否采用整套 21 页讲稿？" if kind=="deck" else "哪种底色便于看清潮线？",
                 "--kind",kind,"--notes",write(name+".json",notes),*extra,*images,sender=sender)
        if sent["status"]!="ready" or sent["id"]!=key:
            raise RuntimeError(sent)

    send("previous","前版 · 深色封面",linked=True)
    first = cli("submit",data["previous"],"--channel","chat","--intent","revise","--feedback","增加浅色对照。")
    token = ["--revision",first["revision"],"--claim",uuid4().hex]
    cli("receive",data["previous"],*token)
    cli("start",data["previous"],*token)
    send("options","两种配色 · 各三张","options",linked=True,parent=["--parent",data["previous"],*token])
    send("other","两种配色 · 各三张",sender=other)
    # An unsent desktop draft based on the initial state predates a chat update.
    stale = root/data["other"]
    digest = json.loads((stale/"request.json").read_text(encoding="utf-8"))["variants"][0]["hash"]
    draft = dict(id=data["other"],revision=uuid4().hex,intent="",feedback="橙色光点再小些。",
                 choices=[dict(hash=digest,decision="open",marks=[],feedback="")])
    (stale/"draft.json").write_text(json.dumps(dict(baseRevision=None,data=draft)), encoding="utf-8")
    cli("submit",data["other"],"--channel","chat","--intent","discuss","--feedback","先核对这版。",sender=other)
    send("single","单稿 · 补充意见")
    send("chat","讨论 · 已在原会话处理")
    cli("submit",data["chat"],"--channel","chat","--intent","discuss","--feedback","这张图还有几种表达方式？")
    send("conflict","不同入口同时提出意见")
    cli("submit",data["conflict"],"--channel","chat","--intent","revise","--feedback","保留浅色背景。")
    cli("submit",data["conflict"],"--channel","chat","--intent","discuss","--feedback","改用深底之前先讨论。",reject=True)
    if not cli("status",data["conflict"]).get("conflict"):
        raise RuntimeError("The stale decision did not create the expected conflict.")
    send("late","新到的单稿")
    late = root/data["late"]
    (late/"request.json").rename(late/"waiting.json")
    send("deck","讲稿 · 第三版","deck")
    (output/"review-fixture.json").write_text(json.dumps(data), encoding="utf-8")
    print("Prepared 8 synthetic rounds under",output)


if __name__=="__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("out",type=Path)
    parser.add_argument("--script",type=Path,required=True)
    parser.add_argument("--voice",type=Path)
    args=parser.parse_args()
    generate(args.out.resolve(),args.script.resolve(),args.voice.resolve() if args.voice else None)
