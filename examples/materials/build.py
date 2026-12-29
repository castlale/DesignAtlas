"""Build the standalone specimens. Works offline from the checked vendor directory."""
from pathlib import Path
from html import escape
from base64 import b64encode
from hashlib import sha256
from itertools import groupby
import argparse
import json
import re
import sys

import prepare

HERE=Path(__file__).resolve().parent
V=HERE/'vendor'
T=HERE/'templates'
ORIGINS=json.loads((HERE/'sources.json').read_bytes())
EDITIONS=json.loads((HERE/'edition.json').read_bytes())
PACKAGES={key.removeprefix("fontsource-variable-"):v for key,v in ORIGINS['packages'].items()}
SHAPES='plus cross dash cross-dash dot dot-dash disc ring line line-vertical weave zigzag zigzag-vertical diagonal diagonal-right-left square box triangle triangle-inverted diamond diamond-box'.split()
PATTERNS='加号 交叉 短横 短横交错 圆点 点划 实心圆 圆环 水平线 竖线 编织 横折线 竖折线 斜线 反斜线 方块 方框 三角 倒三角 菱形 菱框'.split()
HUES='琥珀 蓝 古铜 褐 绯红 青 金 草绿 灰 绿 靛蓝 鸢尾 翡翠 黄绿 灰紫 薄荷 橄榄 橙 粉 梅紫 紫 红 红宝石 鼠尾草 沙黄 天蓝 蓝灰 蓝绿 番茄 紫罗兰 黄'.split()
assert len(HUES)==31 and len(SHAPES)==len(PATTERNS)==21
FAMILIES={'noto-serif-sc':('Florilegium Serif SC Study',200,900,620),
          'noto-sans-sc':('Florilegium Sans SC Study',100,900,470),
          'fraunces':('Fraunces Variable',100,900,520),'space-grotesk':('Space Grotesk Variable',300,700,560)}

def text(path):
    if path.resolve()!=path or not path.is_relative_to(HERE):raise ValueError('Expected an ordinary local file')
    return path.read_text(encoding='utf8')

def compact(row):
    return json.dumps(row,ensure_ascii=False,separators=(',',':')).replace('<',r'\u003c')

def uri(file):
    kind={'jpg':'image/jpeg','woff2':'font/woff2'}[file.suffix[1:]]
    return 'data:'+kind+';base64,'+b64encode(file.read_bytes()).decode()

def substitute(file,parts):
    template=text(T/file)
    assert set(re.findall(r'{{([A-Z]+)}}',template))==set(parts),file
    return re.sub(r'{{([A-Z]+)}}',lambda match:parts[match[1]],template)

def script(file):
    js=re.sub(r'(?m)^//# sourceMappingURL=.*$', '', text(V/file))
    assert '</script' not in js.lower()
    return '<script>'+js+'</script>'

def face(slug):
    family,low,high,_=FAMILIES[slug]
    if slug.startswith('noto-'):
        return text(V/slug/'study.css')
    css=''
    for file in sorted((V/slug).glob('*.woff2')):
        style='italic' if file.stem.endswith('italic') else 'normal'
        css+=("@font-face{font-family:'"+family+"';font-weight:"+f"{low} {high}"+
              ";font-style:"+style+";font-display:swap;src:url("+uri(file)+") format('woff2')}\n")
    assert css
    return css

def art(row):
    return ORIGINS['art'][row['art']]

def sample(row,n):
    id=row['id']
    kind=id
    meta=dict(key=id,name=row['title'])
    method=''
    vendor=''
    pair=extra_css=''
    packs=row.get('packages',[])
    versions=[PACKAGES[k]['name']+' '+PACKAGES[k]['version']+' · '+PACKAGES[k]['license'] for k in packs]
    origin='　/　'.join(versions)
    rights='\n\n'.join(title+'\n'+text(V/k/'LICENSE.txt') for title,k in zip(versions,packs))
    if 'art' in row:
        a=art(row)
        kind='art'
        position={'lily':'50% 19%','amaryllis':'50% 58%','limodorum':'50% 40%','rose':'50% 23%'}[id]
        origin='The Cleveland Museum of Art · '+row['art']+' · CC0'
        rights='\n'.join([a['title'],', '.join(a['artists']),a['date'],a['medium'],a['credit'],a['url'],a['image'],
            'CC0 1.0 · https://creativecommons.org/publicdomain/zero/1.0/'])
        meta.update(position=position,title=a['title'],date=a['date'],url=a['url'],number=row['art'])
        method='复制内嵌 JPEG 的 HTML 图像标签。保留完整原图、替代文字和馆藏编号。'
        src=HERE/'art'/a['filename']
        assert a['sha256']==sha256(src.read_bytes()).hexdigest()
        demo=f"""<div id="plate"><img id="picture" alt="{escape(a['alt'])}" src="{uri(src)}"></div>
          <div class="bar"><button type="button" id="detail" aria-pressed="false">观察局部</button>
          <span id="meta"></span></div>"""
    elif id in FAMILIES:
        kind='font'
        f,minimum,maximum,initial=FAMILIES[id]
        meta.update(family=f,min=minimum,max=maximum,initial=initial)
        vendor='<style id="face">'+face(id)+'</style>'
        method='复制当前 CSS、内嵌字形和许可。'
        if id.startswith('noto-'):
            method+='中文试样仅包含选定字形。填入任意正文时，请使用离线包内 full-fonts 的完整 CSS 与字形文件。'
            origin+='　/　OFL 节选字集，改名 '+f
        else: method+='此处只包含拉丁字形。'
        demo="""<div class="stage specimen"><span id="sample"></span></div>
        <div class="bar"><label for="phrase">样本<select id="phrase"></select></label>
        <label><span>字重　<output id="weightout"></output></span><input id="weight" type="range" step="10"></label>
        <label><span>字号　<output id="sizeout"></output></span><input id="fontsize" type="range" min="20" max="88" value="56"></label>
        <label class="check" hidden><input type="checkbox" id="rotated">竖排</label>
        <label class="check" hidden><input type="checkbox" id="slanted">斜体</label></div>
        <div id="testline"><p id="smaller"></p></div>"""
    elif id=='lucide':
        meta['icons']={k:text(V/'lucide-static'/(k+'.svg')) for k in prepare.ICONS}
        method='复制带当前尺寸、描边和原始版权信息的 SVG。图标若单独作为按钮使用，记得给按钮添加可访问名称。'
        demo="""<div id="symbol"><div class="frame" id="chosen"></div><b id="name"></b></div>
        <div class="bar">
          <label><span>尺寸　<output id="iconout"></output></span><input id="size" type="range" min="16" max="36" value="24" step="2"></label>
          <label><span>线宽　<output id="strokeout"></output></span><input id="stroke" type="range" min="1" max="3" value="2" step="0.25"></label>
        </div><div id="glyphs" aria-label="图标列表"></div>"""
    elif id=='radix-colors':
        meta.update(hues=HUES,scales=json.loads((V/'radix-ui-colors/srgb.json').read_bytes()))
        method='复制当前组的 12 个 CSS 色值和文字用法。按 WCAG 2.2 普通文字的 4.5:1 参考值核对。'
        demo="""<div class="bar"><label>选择色系<select id="family"></select></label><label class="check">
        <input type="checkbox" id="dark">深色样本</label></div>
        <div id="swatches" aria-label="前景色"></div>
        <div id="inktest"><b>花期之外</b><span>04.17　到一层东厅集合</span></div>
        <div id="values"><span id="value"></span><b id="ratio" role="status"></b></div>"""
    elif id=='patternomaly':
        vendor=script('patternomaly/patternomaly.js')
        meta.update(names=dict(zip(SHAPES,PATTERNS)))
        method='复制带内嵌 PNG 平铺单元的 CSS。生成图案后无须在页面再次引入脚本。'
        demo="""<canvas id="weave" aria-label="当前纹理"></canvas><div class="bar">
        <label><span>纹理尺寸　<output id="pitchout"></output></span><input id="pitch" type="range" min="4" max="22" step="2" value="10"></label>
        <label>底色<input id="paper" type="color" value="#f7ecd3"></label><label>图案色<input id="ink" type="color" value="#155849"></label></div>
        <div id="pattern-name" class="sub" aria-live="polite"></div><div id="patterns"></div>"""
    elif id=='motion-animate':
        vendor=script('motion/motion.js')
        lily=ORIGINS['art']['2020.164']
        src=HERE/'art'/lily['filename']
        assert lily['rights']=='CC0' and sha256(src.read_bytes()).hexdigest()==lily['sha256']
        # Copy the interactive part only. Its companion illustration stays outside #demo.
        pair=f"""<div class="pair"><figure>
          <img id="companion" alt="{escape(lily['alt'])}" src="{uri(src)}">
          <figcaption>卷瓣百合 · CMA 2020.164 · CC0</figcaption></figure>"""
        extra_css=text(T/'motion.css')
        rights+='\n\nThe Cleveland Museum of Art · 2020.164 · CC0\n'+lily['title']+'\n'+lily['credit']+'\n'+lily['url']
        method='先在页面引入离线包内 vendor/motion/motion.js。复制下面的触发器、面板和控制逻辑，样式可按项目替换。'
        demo="""<div class="stage motion">
        <button type="button" class="ink" id="toggle" aria-expanded="false" aria-controls="caption">展开图注</button>
        <div id="caption" class="note" inert aria-hidden="true" style="opacity:0;transform:translateY(14px)">
        <b>卷瓣百合　·　鳞茎</b><p>留意纸页下半部的细线，鳞茎与花朵画在同一张纸上。</p></div></div>
        <div class="bar"><label><span>持续时间　<output id="durationout"></output></span>
        <input id="duration" type="range" min="120" max="1000" step="20" value="260"></label>
        <label class="check"><input type="checkbox" id="reduce">减弱动态效果</label></div>
        <p class="sub">跟随系统偏好。勾选后立即切换可见状态。</p>"""
    elif id=='vue-multiselect':
        vendor=script('vue/vue.runtime.global.prod.js')+script('vueform-multiselect/multiselect.global.js')
        vendor+='<style>'+re.sub(r'/\*# sourceMappingURL=.+?\*/','',text(V/'vueform-multiselect/default.css'))+'</style>'
        demo='<div class="stage" id="vueApp"></div>'
        method='复制 Vue 3 运行时示例。依赖文件已在离线包的 vendor 中，表单使用本地选项，不提交任何内容。'
    else: raise ValueError(id)
    page=substitute('sheet.html',dict(ID=id,TITLE=escape(row['title']),EN=escape(row['titleEn']),
        VENDOR=vendor,CSS=text(T/'sheet.css')+extra_css,PAIR=pair,ENDPAIR='</div>' if pair else '',
        DEMO=demo,USE=escape(row['use']),LIMIT=escape(row['avoid']),
        GROUP=row['group'],ORDER=f'{n:02}',ACTION=escape(row['exercise']),METHOD=escape(method),ORIGIN=escape(origin),
        CREDITS=escape(rights),URL=escape(row['url'] if 'url' in row else a['url']),META=compact(meta),LOGIC=text(T/(kind+'.js'))))
    assert len(page.encode())<1024*1024 and not re.search(r'</script.+<script',text(T/(kind+'.js')),re.I)
    return page

def pages():
    cat,options=[],[]
    for group,subset in groupby(EDITIONS,key=lambda x:x['group']):
        cat.append('<h2>'+group+'</h2>')
        options.append('<optgroup label="'+group+'">')
        for row in subset:
            index=EDITIONS.index(row)+1
            id=row['id']
            assert re.fullmatch(r'[a-z][a-z0-9-]*',id)
            title=escape(row['title'])
            cat.append(f'<a href="#{id}"><span>{index:02}</span>{title}</a>')
            options.append(f'<option value="{id}">{index:02}　{title}</option>')
            yield 'snippets/'+id+'.html',sample(row,index)
        options.append('</optgroup>')
    yield 'index.html',substitute('gallery.html',dict(CATEGORIES='\n'.join(cat),OPTIONS='\n'.join(options)))

if __name__=='__main__':
    ap=argparse.ArgumentParser()
    ap.add_argument('--check',action='store_true')
    args=ap.parse_args()
    entries=dict(pages())
    assert len(entries)==14 and len(EDITIONS)==13
    for relative,document in entries.items():
        path=HERE/relative
        if args.check:
            assert path.read_bytes()==document.encode(),relative
        else:
            assert not path.is_symlink()
            path.write_text(document,encoding='utf8',newline='\n')
        print(relative,len(document.encode()))
    print('Verified',len(entries)-1,'specimens')
