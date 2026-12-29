"""Drive the real controls against one fixed exhibit. Arguments: clean evidence dir, Chromium channel, example root."""
import hashlib, json, re, sys
from pathlib import Path
from PIL import Image
from playwright.sync_api import expect, sync_playwright

out, channel, root=Path(sys.argv[1]).resolve(),sys.argv[2],Path(sys.argv[3]).resolve()
out.mkdir(parents=True,exist_ok=False)
source=root/'index.html'
fixture=json.loads((root/'programme.json').read_bytes())
formats=('folio','poster','agenda')
results=dict(browser=channel,offline=True,sha256=hashlib.sha256(source.read_bytes()).hexdigest(),
             matrix=[],checks=[],events=[],day_headers={})
def shot(key,full=False):
    page.screenshot(path=out/(key+'.png'),animations='disabled',full_page=full)
def goto(key,w=1280,h=800):
    page.set_viewport_size(dict(width=w,height=h))
    page.goto('about:blank')
    page.goto(source.as_uri()+'#'+key)
    page.wait_for_function("document.documentElement.dataset.ready==='yes' && document.querySelector('#hero').naturalWidth===618")
    expect(get('html')).to_have_attribute('data-format',key)
    page.evaluate("document.fonts.ready")
    expect(get('#book')).to_be_disabled()
def select_day(fmt,day):
    if fmt!='agenda':
        btn=get(f'[data-day="{day}"]')
        btn.click()
        expect(btn).to_have_attribute('aria-pressed','true')
        expect(get('#day-summary')).to_contain_text(f'4 月 {17+day} 日')
    else:
        expect(get('.days')).to_be_hidden()
        expect(get('.day-block h3')).to_have_count(2)
def wait_modal(code):
    page.wait_for_function("id=>document.activeElement===document.getElementById(id)",arg=code)
    expect(get('#'+code)).to_be_visible()
def close_modal(code,target):
    key('Escape')
    expect(get('#'+code)).to_be_hidden()
    expect(get(target)).to_be_focused()
    expect(get('.modal-backdrop')).to_have_count(0)
def finish(mark):
    page.evaluate("""()=>{
        window.earlyEvents=[];
        for(const event of ['show','shown','hidden']){
            document.getElementById('confirm').addEventListener(event+'.bs.modal',()=>window.earlyEvents.push(event),{once:true});
        }
        document.addEventListener('keydown',e=>window.earlyEvents.push(e.key),{once:true,capture:true});
    }""")
    get('#book').click()
    key('Escape')
    page.wait_for_function("()=>window.earlyEvents.includes('hidden')")
    expect(get('#book')).to_be_focused()
    results.setdefault('fastEscape',{})[mark]=page.evaluate('window.earlyEvents')
    get('#book').click()
    wait_modal('confirm')
    terms=get('#summary dd').all_inner_texts()
    assert len(terms)==4 and '周日' in terms[0] and terms[1]=='15:30 – 16:15' and terms[2]=='二楼版画厅' and terms[3]=='3 人 · 免费',terms
    shot(mark+'-confirm')
    key('Shift+Tab')
    expect(get('#reserve')).to_be_focused()
    key('Tab')
    expect(get('#confirm .exit')).to_be_focused()
    close_modal('confirm','#book')
    key('Enter')
    wait_modal('confirm')
    get('#confirm .actions button').first.click()
    expect(get('#book')).to_be_focused()
    key('Enter')
    wait_modal('confirm')
    get('#reserve').click()
    expect(get('#confirm')).to_be_hidden()
    expect(get('#receipt')).to_be_focused()
    for value in ('4 月 18 日','周日','15:30','3 人','二楼版画厅'):
        expect(get('#receipt')).to_contain_text(value)
    expect(get('#slots')).to_be_hidden()
    shot(mark+'-receipt')
    key('Tab')
    expect(get('#again')).to_be_focused()
    key('Enter')
    expect(get('#slot-1-0')).to_be_focused()
    expect(get('#book')).to_be_disabled()
    expect(get('#complete')).to_be_hidden()
    key('Space')
    expect(get('#slot-1-0')).to_be_checked()
    key('ArrowRight')
    expect(get('#slot-1-2')).to_be_checked()
    results['checks'].append(mark+' confirm tab wrap, Escape and cancel, receipt, restart, arrow skips full')
def run_matrix(fmt):
    goto(fmt)
    for d,day in enumerate(fixture['days']):
        select_day(fmt,d)
        for party in range(1,fixture['capacity']+1):
            get('#people').select_option(str(party))
            for i,(time,place,left) in enumerate(day['places']):
                id=f'slot-{d}-{i}'
                radio=get('#'+id)
                label=get('label[for="'+id+'"]')
                expect(label).to_be_visible()
                assert all(field in radio.get_attribute('aria-label') for field in (day['weekday'],time,place))
                allowed=left>=party
                assert radio.is_enabled()==allowed
                before=get('#choice').inner_text()
                if allowed:
                    label.click()
                    expect(radio).to_be_checked()
                    expect(get('#book')).to_be_enabled()
                    for part in (time,day['weekday'],f'{party} 人'):
                        expect(get('#choice')).to_contain_text(part)
                else:
                    # Playwright waits for a disabled label to become enabled. Tap its actual screen position.
                    label.scroll_into_view_if_needed()
                    box=label.bounding_box()
                    page.mouse.click(box['x']+box['width']/2,box['y']+box['height']/2)
                    expect(radio).not_to_be_checked()
                    expect(get('#choice')).to_have_text(before)
                    expect(label).to_contain_text('已满' if left==0 else f'不足 {party} 人')
                results['matrix'].append([fmt,d,time,party,left,allowed])
    print(fmt,'matrix OK')
def run_task(fmt,w,h):
    mark=fmt+'-'+str(w)
    goto(fmt,w,h)
    key('Tab')
    expect(get('#skip-times')).to_be_focused()
    key('Enter')
    expect(get('#times')).to_be_focused()
    if w<761:
        get('#jump').click()
        expect(get('#open-art' if fmt=='agenda' else '#times')).to_be_focused()
    assert page.evaluate("()=>[...document.querySelector('#exhibition').children][1].id")==('times' if fmt=='agenda' else 'illustrations')
    get('#open-art').click()
    wait_modal('image-dialog')
    expect(get('#picture-title')).to_contain_text('01 / 03')
    key('ArrowLeft')
    expect(get('#picture-title')).to_contain_text('03 / 03')
    expect(get('#intro')).to_contain_text('紫红色')
    key('ArrowRight')
    expect(get('#picture-title')).to_contain_text('01 / 03')
    expect(get('#intro')).to_contain_text('百合')
    key('ArrowRight')
    page.wait_for_function("document.querySelector('#large').naturalWidth===633")
    expect(get('#credit')).to_contain_text('1955.322')
    expect(get('#credit')).to_be_visible()
    colors=page.evaluate("""() => [getComputedStyle(document.querySelector('#credit')).color,
                                     getComputedStyle(document.querySelector('#image-dialog .modal-content')).backgroundColor]""")
    def luminance(rgb):
        channels=[int(c)/255 for c in re.findall(r'\d+',rgb)]
        assert len(channels)==3
        return sum(w*(c/12.92 if c<=.04045 else ((c+.055)/1.055)**2.4)
                   for w,c in zip((.2126,.7152,.0722),channels))
    dark,light=sorted(map(luminance,colors))
    ratio=(light+.05)/(dark+.05)
    assert ratio>=4.5,(fmt,colors,ratio)
    results.setdefault('captionContrast',{})[mark]=round(ratio,3)
    shot(mark+'-full')
    close_modal('image-dialog','#open-art')
    expect(get('#plate-count')).to_contain_text('02 / 03')
    expect(get('#intro')).to_contain_text('黄花')
    get('#rights').click()
    wait_modal('about')
    expect(get('#about .modal-body a')).to_have_count(3)
    get('#about summary').click()
    expect(get('#about pre')).to_contain_text('Bootstrap')
    close_modal('about','#rights')
    select_day(fmt,0)
    get('[for="slot-0-2"]').click()
    get('#people').select_option('2')
    expect(get('#slot-0-2')).to_be_checked()
    get('#people').select_option('3')
    page.mouse.move(0,0)
    expect(get('#slot-0-2')).to_be_disabled()
    expect(get('#slot-0-2')).not_to_be_checked()
    expect(get('#status')).to_contain_text('4 月 17 日 周六 15:30 仅余 2 位')
    expect(get('#book')).to_be_disabled()
    if fmt!='agenda':expect(get('#day-summary')).to_contain_text('1 场可约')
    get('#times').evaluate("e=>e.scrollIntoView({block:'center'})")
    shot(mark+'-invalid')
    get('[for="slot-0-1"]').click()
    expect(get('#status')).to_be_empty()
    select_day(fmt,1)
    if fmt!='agenda':
        expect(get('#book')).to_be_disabled()
        expect(get('#status')).to_contain_text('切换日期')
    get('[for="slot-1-2"]').click()
    for new in formats+ (fmt,):
        get('[data-layout="'+new+'"]').click()
        expect(get('#slot-1-2')).to_be_checked()
        expect(get('#people')).to_have_value('3')
        expect(get('#plate-count')).to_contain_text('02 / 03')
        expect(get('#choice')).to_contain_text('周日')
    shot(mark+'-selected',True)
    results['checks'].append(mark+' figure and rights dialogs, invalidation, preserve selected day, party, slot and plate')
    finish(mark)
    assert page.evaluate("document.documentElement.scrollWidth==innerWidth")
def headers():
    goto('agenda',390,844)
    get('#people').select_option('3')
    page.evaluate("window.scrollTo(0,0)")
    for role,hidden in [('present',False),('hidden',True),('restored',False)]:
        if hidden:page.add_style_tag(content='.day-block h3{color:transparent!important}').evaluate("e=>e.id='remove-one'")
        if role=='restored':get('#remove-one').evaluate("e=>e.remove()")
        shot('scope-'+role)
        results['day_headers'][role]=page.evaluate("""() => ({
           headings:[...document.querySelectorAll('.day-block h3')].filter(e=>getComputedStyle(e).color!=='rgba(0, 0, 0, 0)').map(e=>e.innerText),
           backgrounds:[...document.querySelectorAll('.day-block h3')].map(e=>getComputedStyle(e).backgroundColor),
           bands:[...document.querySelectorAll('.day-block h3')].map(e=>{const r=e.getBoundingClientRect();return [Math.round(r.left),Math.round(r.top),Math.round(r.right),Math.round(r.bottom)]}),
           times:[...document.querySelectorAll('.slot')].map(e=>[e.innerText,e.offsetTop,Math.round(e.getBoundingClientRect().y)]),
           slots:[...document.querySelectorAll('input[name=slot]')].map(e=>[e.value,e.disabled,e.getAttribute('aria-label')])
        })""")
    a,b,c=results['day_headers'].values()
    assert a==c and all(a[x]==b[x] for x in ('times','slots','backgrounds','bands'))
    assert len(a['headings'])==2 and not b['headings']
    # An antialiased circle outside the changed area can round differently after a repaint.
    with Image.open(out/'scope-present.png') as first:
        for stage in ('hidden','restored'):
            with Image.open(out/('scope-'+stage+'.png')) as other:
                assert first.size==other.size==(390,844)
                delta=[(x,y) for y in range(first.height) for x in range(first.width)
                       if first.getpixel((x,y))!=other.getpixel((x,y))]
                inside=sum(any(left<=x<right and top<=y<bottom for left,top,right,bottom in a['bands']) for x,y in delta)
                results[stage+'Pixels']=dict(in_headers=inside,outside_headers=len(delta)-inside)
                assert (500<inside<6000 if stage=='hidden' else inside==0) and len(delta)-inside<100
    results['checks'].append('same appointments, geometry and accessible names fixed, toggled only the two headings, restored both heading areas')
with sync_playwright() as p:
    b=p.chromium.launch(channel=channel,headless=True)
    results['version']=b.version
    ctx=b.new_context(offline=True,locale='zh-CN',reduced_motion='reduce')
    page=ctx.new_page()
    page.set_default_timeout(4700)
    expect.set_options(timeout=4100)
    get=page.locator
    key=page.keyboard.press
    for event,listener in [
        ('pageerror',lambda e:results['events'].append(str(e)[:180])),
        ('console',lambda m:results['events'].append(m.text[:250]) if m.type=='error' else None),
        ('request',lambda r:results['events'].append(r.url[:160]) if not r.url.startswith(('file:','data:')) else None)]:
        page.on(event,listener)
    try:
        for fmt in formats:
            run_matrix(fmt)
            for w,h in ((1280,800),(390,844)):
                run_task(fmt,w,h)
            print(fmt,'tasks OK')
        headers()
        page.emulate_media(reduced_motion='no-preference')
        goto('poster',320,570)
        select_day('poster',1)
        get('#people').select_option('3')
        get('[for="slot-1-2"]').click()
        finish('motion-320')
        assert len(results['matrix'])==54 and not results['events'],results['events'][:2]
        results['completed']=True
        print('DONE matrix',len(results['matrix']),'checks',len(results['checks']))
    except Exception:
        print('events',results['events'][:4])
        shot('failure')
        raise
    finally:
        (out/'result.json').write_text(json.dumps(results,ensure_ascii=False,indent=2),encoding='utf8')
        b.close()
