"""Observe the same viewport and fixture, with and without a visual treatment."""
import sys,json,hashlib
from pathlib import Path
from playwright.sync_api import sync_playwright,expect

out=Path(sys.argv[1]).resolve()
root=Path(sys.argv[3]).resolve()
out.mkdir(exist_ok=False,parents=True)
source=root/'index.html'
formats=['folio','poster','agenda']
events=[]
records=[]
def check():
    return page.evaluate("""() => {
     const over=[...document.querySelectorAll('main *,header *,footer *')]
       .filter(n=>n.offsetWidth && n.scrollWidth>n.clientWidth+2 && !['IMG','SELECT','INPUT'].includes(n.tagName)
         && !n.classList.contains('visually-hidden') && !n.classList.contains('mount'))
       .map(n=>[n.id||n.className,n.scrollWidth-n.clientWidth]);
     const bound=id=>{const r=document.querySelector(id).getBoundingClientRect();return [r.left,r.top,r.right,r.bottom].map(Math.round)};
     const collision=(a,b)=>a[0]<b[2]&&a[2]>b[0]&&a[1]<b[3]&&a[3]>b[1];
     const issues=[];
     for(const [a,b] of [['#latin','#heading'],['#filters','.booking-head h2'],['#party','.booking-head p'],['.magnify','.edition-stamp']]){
       const x=bound(a),y=bound(b); if(x[2]>x[0]&&y[2]>y[0]&&collision(x,y))issues.push(a+' '+b);
     }
     return {w:innerWidth,h:innerHeight,view:document.documentElement.dataset.format,body:document.documentElement.scrollWidth,
       over,issues,art:bound('#art'),title:bound('#heading'),cta:bound('#book'),program:bound('#times'),footer:bound('#foot'),
       fonts:[...document.fonts].filter(f=>f.status==='loaded').map(f=>f.family)};
    }""")
def capture(name,full=False):
    page.screenshot(path=out/(name+'.png'),full_page=full,animations='disabled')
with sync_playwright() as p:
    b=p.chromium.launch(channel=sys.argv[2],headless=True)
    ctx=b.new_context(offline=True,locale='zh-CN',reduced_motion='reduce')
    page=ctx.new_page()
    page.set_default_timeout(4700)
    page.on('pageerror',lambda e:events.append(str(e)[:170]))
    page.on('console',lambda m:events.append(m.text[:220]) if m.type=='error' else None)
    page.on('request',lambda r:events.append(r.url[:120]) if not r.url.startswith(('file:','data:')) else None)
    for k,key in enumerate(formats):
        page.goto(source.as_uri()+'#'+key)
        page.wait_for_function("document.documentElement.dataset.ready==='yes'")
        page.wait_for_function("document.querySelector('#hero').naturalWidth>500")
        expect(page.locator('html')).to_have_attribute('data-format',key)
        for w,h in [(1440,960),(1280,800),(1101,690),(1100,680),(961,660),(960,640),(820,720),
                 (761,610),(760,660),(650,810),(540,780),(539,780),(390,844),(386,760),(385,760),(360,690),(320,570),(1600,1000)]:
            page.set_viewport_size(dict(width=w,height=h))
            page.mouse.move(0,0)
            page.evaluate('document.fonts.ready')
            page.evaluate("window.scrollTo({top:0,behavior:'instant'})")
            page.wait_for_function('window.scrollY===0')
            read=check()
            records.append(read)
            if read['over'] or read['issues'] or read['body']!=w:
                print(key,w,'observations:',read['over'][:4],read['issues'])
            if w in (1280,390,320,820,961,761,1440):
                capture(chr(97+k)+'-'+str(w),w!=1440)
            if w==1280:
                page.locator('#illustrations .next').click()
                page.wait_for_function("document.querySelector('#hero').naturalWidth===633")
                capture(key+'-second',True)
                page.locator('#illustrations .prev').click()
                page.wait_for_function("document.querySelector('#hero').naturalWidth===618")
        print(key,'done')
    (out/'result.json').write_text(json.dumps(dict(hash=hashlib.sha256(source.read_bytes()).hexdigest(),browser=sys.argv[2],version=b.version,events=events,records=records),indent=2),encoding='utf8')
    print('records',len(records),'events',events[:2])
    assert not events and all(r['w']==r['body'] and not r['over'] and not r['issues'] for r in records)
    assert all(r['cta'][3]<=r['h'] for r in records if r['w']==1280)
    b.close()
