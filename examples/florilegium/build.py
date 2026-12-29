"""Assemble the three views from the same data, local fonts, public collection images and Bootstrap."""
import argparse
from base64 import b64encode
from datetime import date
from hashlib import sha256
from html import escape
from pathlib import Path
import re,json
import importlib.util

HERE=Path(__file__).resolve().parent
M=HERE.parent/'materials'
V=M/'vendor'
B=HERE.parent/'bootstrap'
def read(f):
    assert f.resolve()==f and f.is_file()
    return f.read_text(encoding='utf8')
def sources():
    return json.loads((M/'sources.json').read_bytes())
def font(key,title):
    lines=read(V/key/'study.css').splitlines()
    chosen=[rule for rule in lines if any(f'U+{ord(c):04X}' in rule for c in title)]
    assert chosen and all(any(f'U+{ord(c):04X}' in rule for rule in chosen) for c in title)
    return '\n'.join(chosen)
def as_data(f,kind):
    return 'data:'+kind+';base64,'+b64encode(f.read_bytes()).decode()
def icon(key):
    f=read(V/'lucide-static'/(key+'.svg'))
    assert not re.search(r'(?:href=|<script|onload|onclick)',f)
    return f.replace('<svg','<svg aria-hidden="true"')
def render():
    data=json.loads(read(HERE/'programme.json'))
    assert len(data['days'])==2 and len(data['plates'])==3
    assert set(data['copy'])==set(data['plates'])
    first=data['copy'][data['plates'][0]]
    for n,day in enumerate(data['days']):
        assert date.fromisoformat(day['date'])==date(2027,4,17+n)
        assert len(day['places'])==3 and all(0<=left<30 for time,place,left in day['places'])
    refs=[]
    plates=[]
    for code,short in zip(data['plates'],['Lillium Pomponium','Amaryllis Lutes','Limodorum purpureum']):
        original=sources()['art'][code]
        file=M/'art'/original['filename']
        assert sha256(file.read_bytes()).hexdigest()==original['sha256'] and original['rights']=='CC0'
        plates.append(dict(accession=code,label=original['label'],alt=original['alt'],date=original['date'],
            short=short,src=as_data(file,'image/jpeg')))
        fields=[code+' · '+original['title'],', '.join(original['artists']),original['date']+' · '+original['medium'],original['credit']]
        link=original['url']
        refs.append('<p>'+'<br>'.join(map(escape,fields))+f'<br><a target="_blank" rel="noopener noreferrer" href="{link}">{link}</a><span class="offline">{link}</span></p>')
    data['plates']=plates
    bundle=importlib.util.spec_from_file_location('bootstrap_build',B/'build.py')
    mod=importlib.util.module_from_spec(bundle)
    bundle.loader.exec_module(mod)
    vendor=mod.vendor()
    fonts=font('noto-serif-sc',data['title'])+'\n'+font('noto-sans-sc',data['title'])+'\n'
    fonts+="@font-face{font-family:Space;src:url("+as_data(V/'space-grotesk/space-grotesk-latin-wght-normal.woff2','font/woff2')+") format('woff2');font-weight:300 700;font-display:swap;}"
    licenses=["CMA · CC0 1.0 https://creativecommons.org/publicdomain/zero/1.0/"]
    for slug in ('lucide-static','noto-serif-sc','noto-sans-sc','space-grotesk','radix-ui-colors'):
        licenses.append(slug+'\n'+read(V/slug/'LICENSE.txt'))
    licenses+=['Bootstrap 5.3.9 · Popper 2.11.8']+[read(B/'vendor'/f) for f in mod.LICENSES]
    licenses.append("中文标题为 Noto Serif SC 与 Noto Sans SC 的有限字集，已改名 Florilegium Serif SC Study 和 Florilegium Sans SC Study。")
    pairs=dict(INTRO=escape(first),FACES=fonts,VENDOR=vendor,STYLE=read(HERE/'layouts.css'),
        BEHAVIOUR=read(HERE/'visit.js'),DATA=json.dumps(data,ensure_ascii=False,separators=(',',':')).replace('<',r'\u003c'),
        REFERENCES='\n'.join(refs),LICENSES=escape('\n\n'.join(licenses)))
    for tag,name in dict(RIGHT='arrow-right',LEFT='arrow-left',X='x',EXPAND='maximize-2',BOOK='book-open').items():
        pairs[tag]=icon(name)
    return re.sub(r'{{([A-Z]+)}}',lambda m:pairs[m[1]],read(HERE/'page.html'))

if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--check',action='store_true')
    args=parser.parse_args()
    page=render()
    dest=HERE/'index.html'
    print(len(page.encode()),'bytes; sha256',sha256(page.encode()).hexdigest())
    if args.check:assert page==read(dest)
    else:
        assert not dest.is_symlink()
        dest.write_text(page,encoding='utf8',newline='\n')
    assert len(page.encode())<1024*1024,'Eagle text preview size'
