"""Make a small, deterministic local teaching collection from verified, original downloads.
Use the raw npm archives in sources.json, not a node_modules folder. No network or npm scripts.
"""
from pathlib import Path, PurePosixPath
from hashlib import sha256, sha512
from base64 import b64encode
from io import BytesIO
import argparse
import json
import re
import tarfile
import sys

HERE = Path(__file__).resolve().parent
VENDOR = HERE / "vendor"
# Kept deliberately small for single-file HTML. The complete upstream CJK packages accompany the kit.
TEXT = """花期之外植物图谱中的百合与蔷薇版画展纸上春天春日展览阅读手册预约导览请选择时段工作坊图书馆南岸美术馆看见一朵花种子房间口袋收藏夹海风入夜光影岛屿上海设计档案图像展签文字字体细节云层字重视线实用材料青色城市岁月过新余位满额上午下午开放周六日星期周末手工着色叶脉从到藏品四季版画研究所专题每日阶段成果素材浏览全部返回继续查找日期同场不同读法第号厅在一二三四五六七八九十两张画里的花木藏在纸上的时间转换书页之间林野来信展厅入口处随行不变地点月年艺术小幅世界山水南北方花园图版放大对比图文详情调节字级排版零标本沿着枝条读一朵花四月十七日八百零二三月十五日清晨午后印刷的颜色和气味位置对照工作室每张纸上都有一个季节城市里的植物书册很小的展览花期之外制作寻找观察室手绘限量二十人正文字距试排雨落在窗边资料阅读下一页首页总览样本旧书店清单工具箱计划选中可选取消馆藏已约去掉重设次回手册市民报名场馆已选择效果预览开幕特植物志看展指南细看图册细读一朵花春季开放日
，。、（）《》：·？“”——"""
ICONS = """arrow-left arrow-right arrow-up-right chevron-left chevron-right chevron-down chevron-up x
search list filter settings-2 folders folder-open image images
book-open bookmark panels-top-left layout-grid rows-3 eye eye-off info
copy check check-check clipboard clipboard-check download external-link maximize-2
minimize-2 play pause rotate-ccw refresh-cw moon sun calendar-days
clock-3 map-pin ticket leaf flower-2 sprout circle-check circle-alert
volume-2 volume-x contrast accessibility type palette tags mouse-pointer-click""".split()
assert len(ICONS) == len(set(ICONS)) == 56

def put(rel, raw):
    target=HERE/rel
    assert target.resolve()==target and target.is_relative_to(HERE)
    target.parent.mkdir(parents=True,exist_ok=True)
    if isinstance(raw,str):
        raw=raw.encode()
    if target.is_file():
        if target.read_bytes()!=raw:raise ValueError(f"Changed existing file {rel}. Inspect before refreshing.")
        return
    with target.open('xb') as out:out.write(raw)

def member(t,name):
    path=PurePosixPath(name)
    assert not path.is_absolute() and '..' not in path.parts
    obj=t.getmember('package/'+name)
    assert obj.isfile() and 0<obj.size<20_000_000
    return t.extractfile(obj).read()

def verified(folder,key,spec):
    path=folder/(key+'.tgz')
    if path.is_symlink():raise ValueError('Unexpected archive link')
    raw=path.read_bytes()
    assert 'sha512-'+b64encode(sha512(raw).digest()).decode()==spec['integrity']
    t=tarfile.open(mode='r:gz',fileobj=BytesIO(raw))
    package=json.loads(member(t,'package.json'))
    assert all(spec[k]==package[k] for k in ('name','version','license'))
    return t

def cut_fonts(t,key,slug):
    from fontTools import subset, ttLib
    # A new family name and version identify the local OFL study cuts, including in name tables.
    short=slug.replace('noto-','').replace('-sc','')
    family="Florilegium "+short.title()+" SC Study"
    weight='200 900' if short=='serif' else '100 900'
    output=[]
    remaining={ord(c) for c in TEXT if not c.isspace()}
    for rule in member(t,'index.css').decode().split('}'):
        link=re.search(r'url\(\./([-\w./]+)\)',rule)
        if not link or not remaining:continue
        candidates=set()
        for a,b in re.findall(r'U\+([\dA-Fa-f]+)(?:-([\dA-Fa-f]+))?',rule):
            candidates.update(range(int(a,16),int(b or a,16)+1))
        if not candidates & remaining:continue
        src=member(t,link[1])
        ft=ttLib.TTFont(BytesIO(src),recalcTimestamp=False)
        keep=remaining&candidates&set(ft.getBestCmap())
        if not keep:continue
        remaining-=keep
        options=subset.Options()
        options.name_IDs=['*']
        options.name_languages=['*']
        options.notdef_outline=True
        options.recalc_timestamp=False
        cutter=subset.Subsetter(options=options)
        cutter.populate(unicodes=keep)
        cutter.subset(ft)
        names=ft['name']
        for n in [1,3,4,6,16,18,21,25]:
            names.removeNames(nameID=n)
        post=family.replace(' ','')
        for n,value in {1:family,3:post+'-1.0',4:family,6:post,16:family,25:post}.items():
            names.setName(value,n,3,1,0x409)
        body=BytesIO()
        ft.flavor='woff2'
        ft.save(body)
        raw=body.getvalue()
        rebuilt=ttLib.TTFont(BytesIO(raw))
        assert keep<=set(rebuilt.getBestCmap()) and 'fvar' in rebuilt
        ranges=','.join('U+%04X'%u for u in sorted(keep))
        payload=b64encode(raw).decode()
        output.append("@font-face{font-family:'"+family+"';font-style:normal;font-display:swap;font-weight:"+weight+
            ";src:url(data:font/woff2;base64,"+payload+") format('woff2');unicode-range:"+ranges+"}")
    print(key,'chunks',len(output),'bytes',sum(map(len,output)),'unavailable', ''.join(chr(c) for c in sorted(remaining)),flush=True)
    assert not remaining-set(map(ord,'·——'))
    put('vendor/'+slug+'/study.css','\n'.join(output)+'\n')

def extract(folder,fonts=True):
    manifest=json.loads((HERE/'sources.json').read_bytes())
    for key,spec in manifest['packages'].items():
        slug=key.removeprefix('fontsource-variable-')
        with verified(folder,key,spec) as t:
            license_name=next(n for n in ['LICENSE','LICENSE.md','LICENSE.txt'] if 'package/'+n in t.getnames())
            put('vendor/'+slug+'/LICENSE.txt',member(t,license_name))
            if slug.startswith('noto-'):
                if fonts:cut_fonts(t,key,slug)
            elif slug in ['fraunces','space-grotesk']:
                for style in (['normal','italic'] if slug=='fraunces' else ['normal']):
                    name=slug+'-latin-wght-'+style+'.woff2'
                    put('vendor/'+slug+'/'+name,member(t,'files/'+name))
            elif slug=='lucide-static':
                for icon in ICONS:
                    data=member(t,'icons/'+icon+'.svg')
                    assert not re.search(br'<script|href=|\bon\w+=',data,re.I)
                    put('vendor/lucide-static/'+icon+'.svg',data)
            elif slug=='radix-ui-colors':
                table={}
                for name in sorted(x.name[8:-4] for x in t if re.fullmatch(r'package/[a-z]+\.css',x.name)):
                    table[name]={}
                    for mode,suffix in [('light',''),('dark','-dark')]:
                        raw=member(t,name+suffix+'.css').decode()
                        colors=re.findall(r'--'+name+r'-(\d+):\s*(#[a-fA-F0-9]{6});',raw)
                        assert [int(n) for n,_ in colors]==list(range(1,13))
                        table[name][mode]=[color for _,color in colors]
                assert len(table)==31
                put('vendor/'+slug+'/srgb.json',json.dumps(table,indent=2)+'\n')
            else:
                files={'motion':['dist/motion.js'],'patternomaly':['dist/patternomaly.js'],
                       'vue':['dist/vue.runtime.global.prod.js'],
                       'vueform-multiselect':['dist/multiselect.global.js','themes/default.css']}[slug]
                for file in files:put('vendor/'+slug+'/'+Path(file).name,member(t,file))
        print('OK',slug,flush=True)
    for key,work in manifest['art'].items():
        raw=(folder/(key+'-web.jpg')).read_bytes()
        assert work['rights']=='CC0' and sha256(raw).hexdigest()==work['sha256']
        put('art/'+work['filename'],raw)
    print("Source images verified",len(manifest['art']))

if __name__=='__main__':
    ap=argparse.ArgumentParser()
    ap.add_argument('downloads',type=Path)
    ap.add_argument('--skip-fonts',action='store_true')
    args=ap.parse_args()
    extract(args.downloads,not args.skip_fonts)
