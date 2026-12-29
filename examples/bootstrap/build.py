"""Build the offline catalog and optional ready-to-copy kit, without network access."""
from collections import Counter
from hashlib import sha256, sha384, sha512
from base64 import b64encode
from pathlib import Path
import argparse
import html
import json
import re
import zipfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
VERSION = "5.3.9"
ARCHIVES = {
    "bootstrap-5.3.9.tgz": "20cU0rcfw8WdxtVbmfU+xT2EjvVTw9Ror/h1Qvd7DXCujRg8OO9mdBCsmTHdJFf3BuadmBNJtgIuUXsBqSkk/w==",
    "popper-core-2.11.8.tgz": "P1st0aksCrn9sGZhp8GMYwBnQsbvAWsZAX44oXNNvLHGqAOcoVxmjZiohstwQ7SqKnbR47akdNi+uleWD8+g6A==",
}
SRI = {
    "bootstrap.min.css": "yEPZ7jP9S0QKiUQ0m3jjsO4ProIW7wvR9gXkI7JOGa2XVsw53Yke2bsdkBbjmmiX",
    "bootstrap.bundle.min.js": "WyOxWvTyr1QaMPfiPJSv76iReVthorl5uWlFtZPyK0IEB0hGzo9y5Bp9mYanr8Bu",
}
LICENSES = {
    "LICENSE-bootstrap.txt": "bc0cd18d94c028f1c0b62ec9fdaddcb9921c1e07c29cf52dc7df8cca9daf2488",
    "LICENSE-popper.txt": "bf67e2c9b7974543bb18ced3a0b37f53729aaff953b442dd89a3adaf90fd93e8",
}
# All 24 component topics in the official 5.3 sidebar, plus forms and tables.
COMPONENTS = set(("accordion alerts badge breadcrumb buttons button-group card carousel close-button "
                  "collapse dropdowns list-group modal navbar navs-tabs offcanvas pagination placeholders "
                  "popovers progress scrollspy spinners toasts tooltips").split())


def check(ok, reason):
    if not ok:
        raise ValueError(reason)


def local_file(path):
    if not path.resolve().is_relative_to(ROOT / "examples") or path.is_symlink():
        raise ValueError(f"Not a local example file {path.name}")
    return path.read_text(encoding="utf-8-sig")


def vendor():
    files = {}
    for name in [*SRI, *LICENSES]:
        raw = (HERE / "vendor" / name).read_bytes()
        if name in SRI:
            check(b64encode(sha384(raw).digest()).decode() == SRI[name], "Unexpected Bootstrap build")
        else:
            check(sha256(raw).hexdigest() == LICENSES[name], "License changed")
        files[name] = raw.decode("utf-8")
    notice = "\n\n".join(files[x] for x in LICENSES)
    # Inline copies do not reference separate development maps. Original files stay byte exact.
    css = files["bootstrap.min.css"].split("/*# sourceMappingURL=")[0].rstrip()
    js = files["bootstrap.bundle.min.js"].split("//# sourceMappingURL=")[0].rstrip()
    return f"<!--\n{notice}\n-->\n<style id=\"bs-style\">{css}</style>\n<script id=\"bs-script\">{js}\n</script>"


def read_items():
    files = {p.stem: p for p in (HERE / "snippets").glob("*.html")}
    data = json.loads((ROOT / "kit/resources/catalog.json").read_text(encoding="utf-8-sig"))
    rows, ids = [], []
    for r in data:
        if not r["id"].startswith("bootstrap-"):
            continue
        slug = r["id"].removeprefix("bootstrap-")
        check(re.fullmatch("[a-z]+(-[a-z]+)*", slug), "Bad key")
        check(r["snippet"] == slug and r["examples"][0] == "examples/bootstrap/README.md", "Bad locator")
        cn, title = r["name"].split(" · Bootstrap ")
        check(r["url"].startswith("https://getbootstrap.com/docs/5.3/"), slug)
        check(r["platform"] == "Web · Bootstrap " + VERSION, slug)
        if slug in COMPONENTS:
            check(r["url"].endswith("/components/" + slug + "/"), slug)
        source = local_file(files.pop(slug)).strip()
        check(not re.search(r'\b(?:href|src)\s*=\s*["\'](?!#)', source, re.I), slug)
        ids.extend(re.findall(r'\bid="([^"]+)"', source))
        rows.append(dict(key=slug, name=cn, title=title, group=r["kind"], keywords=r["tags"],
                         use=r["use"], avoid=r["avoid"], action=r["exercise"], url=r["url"],
                         code=source))
    check(len(rows) == 36 and not files, "Snippet list out of sync")
    check(not COMPONENTS.difference(r["key"] for r in rows), "Missing official component")
    check(len({r["url"] for r in rows}) == len(rows), "Duplicate upstream section")
    dupes = [key for key, n in Counter(ids).items() if n > 1]
    check(not dupes, "Repeated HTML IDs " + str(dupes))
    return rows


def head(title):
    return ('<!doctype html>\n<html lang="zh-CN"><head><meta charset="utf-8">\n'
            '<meta name="viewport" content="width=device-width, initial-scale=1">\n'
            f'<title>{html.escape(title)}</title>\n')


def standalone(row):
    return (head(row["name"] + " · Bootstrap " + VERSION) + vendor() +
            '\n</head><body><main style="max-width:42rem;margin:8vh auto;padding:1rem">'
            f'\n<!-- {row["url"]} -->\n{row["code"]}\n</main></body></html>\n')


def compose(filename, parts):
    template = local_file(HERE / filename)
    front = local_file(ROOT / "examples/crossing/index.html")
    # Use the original ferry study only on the cover, never inside the copied components.
    art = re.search(r'<svg class="harbour".+?</svg>', front, flags=re.S)
    check(art and not re.search(r"<script|on\w+=|href=\"(?!#)", art[0], re.I), "Unexpected cover")
    for name, value in {"VENDOR": vendor(), "ART": art[0], **parts}.items():
        key = "{{" + name + "}}"
        check(template.count(key) == 1, name)
        template = template.replace(key, value)
    return template.rstrip() + "\n"


def render(rows):
    data = json.dumps(rows, ensure_ascii=False, separators=(",", ":")).replace("<", r"\u003c")
    return compose('gallery.html.in', {"ITEMS": data})


def booking(rows):
    keys = ("select", "radio", "checkbox")
    content = {r["key"].upper(): r["code"] for r in rows if r["key"] in keys}
    check(len(content) == len(keys), "Missing fare selection")
    return compose("booking.html.in", content)


def make_kit(destination, items, gallery, archives=None):
    packages = {}
    if archives:
        for name, expected in ARCHIVES.items():
            data = (archives / name).read_bytes()
            check(b64encode(sha512(data).digest()).decode() == expected, "Unexpected npm archive " + name)
            packages[name] = data
    destination = Path(destination)
    destination.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(destination, "x", compression=zipfile.ZIP_DEFLATED, compresslevel=8) as z:
        z.writestr('index.html', gallery)
        z.writestr('booking.html', booking(items))
        for name, data in packages.items():
            z.writestr("upstream/" + name, data)
        z.write(HERE / 'README.md', 'README.md')
        z.writestr('catalog.json', json.dumps(items, ensure_ascii=False, indent=2))
        for name in [*SRI, *LICENSES]:
            z.write(HERE / "vendor" / name, 'vendor/' + name)
        for r in items:
            key = r["key"]
            z.writestr(f"snippets/{key}.html",r["code"] + "\n")
            z.writestr(f"standalone/{key}.html",standalone(r))
        starter = (head("Bootstrap 离线起点") +
                   '<link rel="stylesheet" href="vendor/bootstrap.min.css">\n'
                   '<script src="vendor/bootstrap.bundle.min.js"></script>\n'
                   '</head><body><main class="container py-5">\n'
                   '<!-- 在这里放入 snippets 里的片段，保留片段中的脚本。 -->\n' +
                   next(r["code"] for r in items if r["key"]=="accordion") +
                   '\n</main></body></html>\n')
        z.writestr("starter.html", starter)


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--check",action="store_true")
    ap.add_argument("--zip",type=Path)
    ap.add_argument("--archives",type=Path,help="Optional folder containing both original npm archives")
    ap.add_argument("--cards",type=Path,help="New folder for one self-contained showcase per item")
    options = ap.parse_args()
    items = read_items()
    full = render(items)
    for filename, document in (("index.html", full), ("booking.html", booking(items))):
        target = HERE / filename
        if options.check:
            check(local_file(target) == document, "Regenerate " + filename + " from source")
        elif not target.exists() or local_file(target) != document:
            target.write_text(document,encoding="utf-8",newline="\n")
    if options.zip:
        make_kit(options.zip, items, full, options.archives)
    if options.cards:
        options.cards.mkdir(parents=True, exist_ok=False)
        for item in items:
            (options.cards / (item["key"] + ".html")).write_text(
                render([item]),encoding="utf8",newline="\n")
    print("Verified",len(items),"subjects,",len(COMPONENTS),"component topics,",len(full.encode()),"bytes")
