"""Run the collection in an offline Chromium profile. No OS clipboard, no remote requests."""
import re,sys,json,traceback
from pathlib import Path
from hashlib import sha256
from playwright.sync_api import sync_playwright,expect

out=Path(sys.argv[1]).resolve()
out.mkdir(parents=True,exist_ok=False)
channel=sys.argv[2]
root=Path(sys.argv[3]).resolve()
rows=json.loads((root/'edition.json').read_bytes())
events=[]
failures=[]
done=[]
def record():
    data=dict(browser=channel,version=browser.version,offline=True,entries=done,events=events,failures=failures)
    (out/'result.json').write_text(json.dumps(data,ensure_ascii=False,indent=2),encoding='utf8')
def open_sheet(path):
    page.goto(path.as_uri(),wait_until='load')
    page.wait_for_function("document.documentElement.dataset.ready==='yes'",timeout=3500)
def change(id,value):
    page.locator('#'+id).evaluate("(input,value)=>{input.value=value;input.dispatchEvent(new Event('input',{bubbles:true}));}",str(value))
def shot(id,full=False):
    page.screenshot(path=out/(id+'.png'),animations='disabled',full_page=full)
def check(id,group):
    source=page.locator('#snippet')
    if group=='图版':
        assert page.evaluate("document.querySelector('#picture').naturalWidth>600")
        page.locator('#detail').click()
        expect(page.locator('#plate')).to_have_class('detail')
        page.locator('#detail').click()
        assert 'data:image/jpeg;base64,' in source.input_value()
    if group=='字体':
        page.locator('#phrase').select_option(index=2)
        change('fontsize',36);change('weight',500)
        page.evaluate('document.fonts.ready')
        assert page.evaluate("""()=> Array.from(document.fonts).some(f=>f.status==='loaded') &&
          getComputedStyle(document.querySelector('#sample')).fontWeight==='500'""")
        assert "font-weight:500" in source.input_value()
        if id.startswith('noto'):
            page.locator('#rotated').check()
            expect(page.locator('#sample')).to_have_css('writing-mode','vertical-rl')
            change('fontsize',88)
            page.set_viewport_size(dict(width=320,height=620))
            assert page.evaluate("document.documentElement.scrollWidth<=innerWidth+1"),'vertical specimen overflow'
        if id=='fraunces':
            page.locator('#slanted').check()
            expect(page.locator('#sample')).to_have_css('font-style','italic')
    if id=='lucide':
        expect(page.locator('#glyphs svg')).to_have_count(56)
        page.locator('[data-icon="calendar-days"]').click()
        change('size',16);change('stroke',1.25)
        expect(page.locator('#chosen svg')).to_have_attribute('width','16')
        expect(page.locator('#chosen svg')).to_have_attribute('stroke-width','1.25')
        assert 'lucide-calendar-days' in source.input_value()
    if id=='radix-colors':
        expect(page.locator('#family option')).to_have_count(31)
        page.locator('#family').select_option('blue')
        page.locator('#dark').check()
        page.locator('#swatches button').first.click()
        expect(page.locator('#ratio')).to_contain_text("1.00 : 1")
        page.locator('#swatches button').last.click()
        expect(page.locator('#ratio')).to_contain_text("达到")
        assert '--blue-12:' in source.input_value()
        assert page.evaluate("""() => {
          const sw = document.querySelector('#swatches');
          let pairs = new Set();
          for (const mode of [true,false]) {
            const family=document.querySelector('#family');
            document.querySelector('#dark').checked=mode;
            for(const o of family.options){
              family.value=o.value;family.dispatchEvent(new Event('input'));
              if(!Array.from(sw.children).every(x=>x.style.backgroundColor))return false;
              pairs.add(sw.lastChild.title+sw.firstChild.title);
            }
          }
          return pairs.size===62
        }""")
    if id=='patternomaly':
        expect(page.locator('#patterns button')).to_have_count(21)
        change('pitch',14)
        n=page.evaluate("""()=>{let codes=new Set();for(const el of document.querySelectorAll('#patterns button')){
          el.click();codes.add(document.querySelector('#snippet').value.split('data:image/png;base64,')[1].split(')')[0])}return codes.size}""")
        assert n==21, n
        page.locator('[data-pattern="weave"]').click()
        assert 'weave' in source.input_value()
    if id=='motion-animate':
        page.emulate_media(reduced_motion='no-preference')
        assert page.evaluate("document.querySelector('#companion').naturalWidth>600")
        assert 'data:image/jpeg' not in source.input_value()
        change('duration',1000)
        page.locator('#toggle').click()
        page.wait_for_timeout(140)
        opacity=float(page.locator('#caption').evaluate("e=>getComputedStyle(e).opacity"))
        assert 0<opacity<1,opacity
        page.locator('#toggle').click()
        expect(page.locator('#caption')).to_have_css('opacity','0')
        page.locator('#reduce').check()
        page.locator('#toggle').click()
        assert page.locator('#caption').evaluate("e=>getComputedStyle(e).opacity==='1'&&!e.inert")
        page.emulate_media(reduced_motion='reduce')
        page.locator('#reduce').uncheck()
        page.locator('#toggle').click()
        assert page.locator('#caption').evaluate("e=>getComputedStyle(e).opacity==='0'&&e.inert")
        page.emulate_media(reduced_motion='no-preference')
        page.locator('#toggle').click()
        page.wait_for_timeout(105)
        page.evaluate("""()=>{for(let i=0;i<2;i++) document.querySelector('#toggle').click();
            document.querySelector('#reduce').click()}""")
        for delay in (0,150):
            page.wait_for_timeout(delay)
            assert page.locator('#caption').evaluate("e=>getComputedStyle(e).opacity==='1'&&!e.inert")
    if id=='vue-multiselect':
        expect(page.locator('.multiselect')).to_have_count(1)
        field=page.locator('input.multiselect-tags-search')
        field.fill('花')
        expect(page.locator('.multiselect-option').first).to_be_visible()
        page.keyboard.press('Enter')
        expect(page.locator('#picked')).to_contain_text('已选 1')
        field.fill('不存在')
        expect(page.locator('.multiselect-no-results')).to_be_visible()
        field.fill('图版');page.keyboard.press('Enter')
        expect(page.locator('#picked')).to_contain_text('已选 2')
        expect(page.locator('#picked')).to_contain_text('图版里的秘密')
        page.locator('#clear').click()
        expect(page.locator('#picked')).to_have_text('尚未选择')
    page.locator('#example summary').click()
    expect(source).to_be_visible()
    page.locator('#copy').click()
    expect(page.locator('#copied')).to_have_text('已复制')
    value=source.input_value()
    assert len(value)>90 and value==page.evaluate('window.testCopy')
    page.locator('#license summary').click()
    assert len(page.locator('#credits').text_content())>100
    for width in [320,390,650,651,810,1200]:
        page.set_viewport_size(dict(width=width,height=760))
        bounds=page.evaluate("document.documentElement.scrollWidth-innerWidth")
        assert bounds<=1, ('overflow',width,bounds)
    return len(value)

with sync_playwright() as p:
    browser=p.chromium.launch(channel=channel,headless=True)
    try:
        ctx=browser.new_context(offline=True,locale='zh-CN')
        page=ctx.new_page()
        page.set_default_timeout(4000)
        page.add_init_script("Object.defineProperty(navigator,'clipboard',{value:{writeText:async x=>{window.testCopy=x}},configurable:true});")
        page.on('request',lambda req:events.append(req.url[:130]) if not req.url.startswith(('file:','data:')) else None)
        page.on('pageerror',lambda e:events.append(str(e)[:250]))
        page.on('console',lambda m:events.append(m.text[:220]) if m.type=='error' else None)
        for row in rows:
            id=row['id']
            path=root/'snippets'/(id+'.html')
            try:
                page.set_viewport_size(dict(width=1020,height=840))
                open_sheet(path)
                page.evaluate("document.fonts.ready")
                shot(id)
                page.set_viewport_size(dict(width=390,height=780))
                shot(id+'-small',True)
                copied=check(id,row['group'])
                done.append(dict(id=id,sha256=sha256(path.read_bytes()).hexdigest(),copied=copied))
                print('PASS',id,copied)
            except Exception as exc:
                print('FAIL',id,str(exc)[:160])
                shot(id+'-issue')
                failures.append([id,traceback.format_exc(limit=2)[-520:]])
            record()
        page.set_viewport_size(dict(width=1400,height=930))
        page.goto((root/'index.html').as_uri())
        frame=page.frame_locator('#sheet')
        expect(frame.locator('html')).to_have_attribute('data-ready','yes')
        shot('index')
        for r in rows:
            page.locator('a[href="#'+r['id']+'"]').click()
            expect(frame.locator('html')).to_have_attribute('data-key',r['id'])
            expect(frame.locator('html')).to_have_attribute('data-ready','yes')
        page.set_viewport_size(dict(width=390,height=740))
        page.locator('#jump').select_option('lucide')
        expect(frame.locator('#glyphs svg')).to_have_count(56)
        shot('index-small')
        page.go_back()
        expect(page).to_have_url(re.compile(r'#vue-multiselect$'))
        expect(page.locator('#jump')).to_have_value('vue-multiselect')
        expect(frame.locator('#vueApp')).to_be_visible()
        page.go_forward()
        expect(page).to_have_url(re.compile(r'#lucide$'))
        expect(frame.locator('#glyphs svg')).to_have_count(56)
        print('checked',len(done),'faults',len(failures),'errors',events[:3])
        assert not failures and not events
        print('DONE')
    finally:
        record()
        browser.close()
