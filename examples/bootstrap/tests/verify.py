"""Run with Python 3.12+, Playwright and an installed Edge or Chrome. Never touch OS clipboard."""
import argparse
import hashlib
import json
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright, expect
from controls import check_item

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import build

ap=argparse.ArgumentParser()
ap.add_argument("output",type=Path)
ap.add_argument("mode",choices=["gallery","standalone","combined","layout","cards","booking"])
ap.add_argument("--browser",choices=["msedge","chrome"],default="msedge")
ap.add_argument("--kit",type=Path)
ap.add_argument("--cards",type=Path)
args=ap.parse_args()
root=args.kit or build.HERE
out=args.output.resolve()
out.mkdir(parents=True,exist_ok=False)
rows=build.read_items()
gallery=root/"index.html"
assert build.local_file(build.HERE/"index.html")==build.render(rows)==gallery.read_text(encoding="utf8")
combined = out/'combined.html'
if args.mode=='combined':
    combined.write_text(build.head("同页复用检查")+build.vendor()+'</head><body><main class="container py-4">' +
        ''.join('<section class="mb-5 p-3 border" data-id="'+r["key"]+'">'+r["code"]+'</section>' for r in rows) +
        '</main></body></html>',encoding='utf8')
results=[]
errors=[]
external=[]
faults=[]
caps=[]
def picture(filename):
    page.screenshot(path=out/(filename+'.png'),animations='disabled',full_page=True)
def dump():
    record=dict(mode=args.mode,browser=args.browser,version=browser.version,offline=True,
        gallery=hashlib.sha256(gallery.read_bytes()).hexdigest(),results=results,
        errors=errors,external=external,failures=faults,checks=caps)
    (out/'result.json').write_text(json.dumps(record,ensure_ascii=False,indent=2),encoding='utf8')

def open_local(path):
    page.goto(path.resolve().as_uri(),wait_until="load")
    assert page.evaluate("bootstrap.Modal.VERSION")=='5.3.9'

def directory(key):
    toggle=page.locator('#picker')
    if toggle.is_visible() and not page.locator('#directory').is_visible():
        toggle.click()
    page.locator('#shelf [data-key="'+key+'"]').click()

def checklayout():
    for width,height in [(320,500),(390,844),(670,580),(671,760),(767,665),(768,665),(940,610),
                         (1050,705),(1051,720),(1280,800),(1540,980)]:
        page.set_viewport_size(dict(width=width,height=height))
        policy=page.evaluate("""() => {
          const out=[], page=document.getElementById('page'), box=document.getElementById('example');
          const buttons=[...document.querySelectorAll('#shelf button')];
          function measure(key,mode) {
            const rect=page.getBoundingClientRect();
            if(document.documentElement.scrollWidth>innerWidth+1||rect.right>innerWidth+1)
              out.push([key,mode,'document',document.documentElement.scrollWidth,innerWidth]);
            if(mode==='live' && box.scrollWidth>box.clientWidth+1)
              out.push([key,mode,'example',box.scrollWidth,box.clientWidth]);
          }
          for(const b of buttons) {
            b.click();
            document.getElementById('live').click();
            measure(b.dataset.key,'live');
            document.getElementById('code').click();
            measure(b.dataset.key,'code');
          }
          document.getElementById('live').click();
          return out;
        }""")
        print("layout",width,len(policy),policy[:3])
        if policy: faults.append([width,policy])
        results.append([width,height,len(rows),'demo+code'])
        if width in (320,390,940,1051,1280):
            directory('accordion')
            picture('gallery-'+str(width))
            directory('tables')
            picture('table-'+str(width))
        dump()

def check_booking():
    file = root/"booking.html"
    assert file.read_text(encoding='utf8') == build.booking(rows)
    open_local(file)
    form = page.locator('#fare')
    expect(form.locator('.step')).to_have_count(3)
    expect(page.locator('#total')).to_have_text('¥ 24')
    for width in (320,390,740,741,860,940,1280,1540):
        page.set_viewport_size({'width':width,'height':844})
        assert page.evaluate("document.documentElement.scrollWidth <= window.innerWidth"), width
        assert page.locator('.dock').is_visible() == (width<=740)
    caps.append('width, compact total and desktop statement')
    for width in (1280,390):
        page.set_viewport_size({'width':width,'height':844})
        for key,base in [('adult',24),('child',12),('family',36)]:
            form.locator('#qy-type').select_option(key)
            for button, area in [('deck','甲板'),('cabin','客舱')]:
                form.locator('#qy-'+button).check()
                for storage,cycle in [(0,0),(3,0),(0,8),(3,8)]:
                    form.locator('#qy-storage').set_checked(storage>0)
                    form.locator('#qy-cycle').set_checked(cycle>0)
                    total = f'¥ {base+storage+cycle}'
                    expect(page.locator('#total')).to_have_text(total)
                    expect(page.locator('#compact')).to_have_text(total)
                    expect(page.locator('#area')).to_have_text(area)
                    expect(page.locator('#qy-zone')).to_have_text('已选'+area)
                    expect(page.locator('#base')).to_have_text('¥ '+str(base))
                    expect(page.locator('#qy-price')).to_contain_text('¥ '+str(base))
                    expect(page.locator('#qy-extra-cost')).to_have_text('附加费 ¥ '+str(storage+cycle))
                    results.append([width,key,area,storage,cycle,total])
        page.evaluate("window.scrollTo(0,0)")
        page.screenshot(path=out/("fare-"+str(width)+".png"))
        if width==390:
            page.locator('.dock a').click()
            expect(page.locator('#bill')).to_be_in_viewport(ratio=.99)
            page.wait_for_function("""() => document.querySelector('.reset').getBoundingClientRect().bottom
                < document.querySelector('.dock').getBoundingClientRect().top""")
            expect(page.locator('.dock a')).to_have_attribute('href','#fare')
            page.screenshot(path=out/"fare-review.png")
            page.locator('.dock a').click()
            expect(page.locator('#fare h1')).to_be_in_viewport()
            expect(page.locator('.dock a')).to_have_attribute('href','#bill')
            page.locator('.dock a').click()
            expect(page.locator('.dock a')).to_have_attribute('href','#fare')
        page.locator('.reset').click()
        expect(page.locator('#total')).to_have_text('¥ 24')
        expect(page.locator('#qy-type')).to_have_value("adult")
        expect(page.locator('#qy-type')).to_be_focused()
        expect(page.locator('#qy-deck')).to_be_checked()
        expect(page.locator('#qy-extra-cost')).to_have_text('附加费 ¥ 0')
        expect(page.locator('#qy-zone')).to_have_text('已选甲板')
        caps.append('reset after changes at '+str(width))
    if args.kit:
        open_local(root/'starter.html')
        check_item(page,'accordion')
        caps.append('relative starter assets and interaction')


with sync_playwright() as p:
    browser=p.chromium.launch(channel=args.browser,headless=True)
    try:
        ctx=browser.new_context(offline=True,locale='zh-CN',viewport={'width':1300,'height':890},
            reduced_motion="reduce" if args.mode in ('combined','layout') else "no-preference")
        page=ctx.new_page()
        page.set_default_timeout(4200)
        expect.set_options(timeout=2900)
        page.on('pageerror',lambda e:errors.append(str(e)))
        page.on('console',lambda m:errors.append(m.text[:240]) if m.type=='error' else None)
        page.on('request',lambda req:external.append(req.url[:170]) if not req.url.startswith(('file:','data:')) else None)
        # Intercept writes in the isolated test page before any copy button can be pressed.
        page.add_init_script("""Object.defineProperty(navigator,'clipboard',{value:{
           writeText:async s=>{window.saved=s}
        },configurable:true});""")
        if args.mode=='combined':
            open_local(combined)
            assert page.evaluate("new Set([...document.querySelectorAll('[id]')].map(x=>x.id)).size===document.querySelectorAll('[id]').length")
            caps.append('IDs unique')
        if args.mode in ('gallery','layout'):
            open_local(gallery)
            expect(page.locator('#shelf button')).to_have_count(len(rows))
            expect(page.locator('#shelf h2')).to_have_count(6)
        if args.mode=='booking':
            check_booking()
        elif args.mode=='layout':
            checklayout()
        else:
            for row in rows:
                slug=row['key']
                try:
                    if args.mode=='gallery':
                        directory(slug)
                        expect(page.locator('#cn')).to_have_text(row['name'])
                        assert page.locator('#docs').get_attribute('href')==row['url']
                        page.locator('#code').click()
                        assert page.locator('#raw').text_content()==row['code']
                        page.locator('#copy').click()
                        assert page.evaluate("window.saved") ==row['code']
                        page.locator('#full').click()
                        copied=page.evaluate("window.saved")
                        assert copied==build.standalone(row).replace('\r\n','\n'),"standalone copy differs"
                        (out/(slug+'.html')).write_text(copied,encoding="utf8")
                        page.locator('#live').click()
                        if slug=='accordion': picture('first')
                    elif args.mode=='cards':
                        file=args.cards/(slug+'.html')
                        assert file.read_text(encoding="utf8")==build.render([row])
                        page.set_viewport_size({'width':840,'height':800})
                        open_local(file)
                        expect(page.locator('#cn')).to_have_text(row['name'])
                        expect(page.locator('#picker')).to_be_hidden()
                        expect(page.locator('#directory')).to_be_hidden()
                        page.locator('#code').click()
                        assert page.locator('#raw').text_content()==row['code']
                        page.locator('#full').click()
                        assert page.evaluate('window.saved')==build.standalone(row).replace('\r\n','\n')
                        page.locator('#live').click()
                        picture(slug)
                    elif args.mode=='standalone':
                        file=out/(slug+'.html')
                        if args.kit:
                            file=root/'standalone'/file.name
                            assert file.read_text(encoding='utf8')==build.standalone(row).replace('\r\n','\n')
                        else:
                            file.write_text(build.standalone(row),encoding='utf8')
                        page.set_viewport_size({'width':390,'height':780})
                        open_local(file)
                    elif args.mode=='combined':
                        page.locator('section[data-id="'+slug+'"]').scroll_into_view_if_needed()
                    check_item(page,slug)
                    if args.mode=='gallery':
                        page.locator('#restore').click()
                        if slug in ['accordion','modal','tables','range','dropdowns','carousel']:
                            picture(slug)
                    results.append(slug)
                    print('PASS',slug)
                except Exception as exc:
                    faults.append((slug,str(exc)[:1200]))
                    print('FAIL',slug,str(exc)[:160])
                    picture('failure-'+slug)
                    if args.mode=='gallery':open_local(gallery)
                    if args.mode=='combined':open_local(combined)
                dump()
            if args.mode=='gallery':
                page.locator('#finder').fill('改签 对话框')
                expect(page.locator('#cn')).to_have_text('模态对话框')
                expect(page.locator('#shelf button:visible')).to_have_count(1)
                page.locator('#finder').fill('无匹配示例-718192')
                expect(page.locator('#empty')).to_be_visible()
                page.keyboard.press('Escape')
                expect(page.locator('#finder')).to_have_value('')
                expect(page.locator('#cn')).to_have_text('模态对话框')
                caps.append('filter, empty, escape, restore')
                page.locator('#terms').click()
                expect(page.locator('#licenses')).to_contain_text('Federico Zivolo')
                page.keyboard.press('Escape')
                caps.append('attribution')
                page.set_viewport_size({'width':390,'height':844})
                directory('navbar')
                check_item(page,'navbar')
                directory('select')
                expect(page.locator('#qy-type')).to_be_visible()
                caps.append('mobile directory and navbar')
                page.locator('#picker').click()
                page.locator('#finder').fill('无匹配示例-718192')
                page.keyboard.press('Escape')
                page.keyboard.press('Escape')
                expect(page.locator('#picker')).to_be_focused()
                caps.append('mobile escape and focus')
        page.wait_for_timeout(600)
        print('checked',len(results),'errors',errors[:3],'failures',len(faults),'external',external[:2])
        assert not errors and not faults and not external
        caps.append('DONE')
    finally:
        dump()
        browser.close()
