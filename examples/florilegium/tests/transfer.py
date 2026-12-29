"""Exercise selection changes in three existing offline examples. No production data or persistence."""
import sys,json
from pathlib import Path
from hashlib import sha256
from playwright.sync_api import sync_playwright,expect

out,channel=Path(sys.argv[1]).resolve(),sys.argv[2]
examples=Path(__file__).resolve().parents[2]
out.mkdir(parents=True,exist_ok=False)
proof={'cases':[],'errors':[],'hashes':{},'browser':channel}
def load(relative):
    p=examples/relative
    assert p.resolve()==p
    proof['hashes'][relative]=sha256(p.read_bytes()).hexdigest()
    page.goto(p.as_uri())
def mark(case,selectors):
    assert page.evaluate("document.documentElement.scrollWidth<=innerWidth")
    values={selector:get(selector).inner_text() for selector in selectors}
    page.screenshot(path=out/f'{case}-{width}.png',full_page=True,animations='disabled')
    proof['cases'].append(dict(case=case,width=width,fields=values))
def museum():
    load('florilegium/index.html')
    get('[data-layout="agenda"]').click()
    get('[for="slot-0-2"]').click()
    get('#people').select_option('3')
    expect(get('#book')).to_be_disabled()
    expect(get('#status')).to_contain_text('4 月 17 日 周六 15:30')
    expect(get('#slot-1-2')).to_be_enabled()
    expect(get('input:checked')).to_have_count(0)
    get('#times').evaluate("x=>x.scrollIntoView()")
    mark('needs-new-choice',['#choice','#status','[for="slot-0-2"] .left','[for="slot-1-2"] .left'])
    get('[for="slot-1-2"]').click()
    get('[data-layout="folio"]').click()
    expect(get('#choice')).to_contain_text('周日')
    get('#book').click()
    expect(get('#summary')).to_contain_text('二楼版画厅')
    page.keyboard.press('Escape')
    expect(get('#book')).to_be_focused()
    mark('new-choice',['#choice','#day-summary'])
def ferry():
    load('crossing/index.html')
    when=get('#departure-time')
    expect(when).to_have_text('16:40')
    stop=get('#disruption')
    stop.focus()
    page.keyboard.press('Space')
    expect(when).to_have_text('17:00')
    expect(get('#berth')).to_have_text('2 号泊位')
    expect(get('#choices button').first).to_be_disabled()
    expect(get('#ticket-advice')).to_contain_text('原票请向站务确认')
    mark('follow-next',['#departure-time','#berth','#ticket-advice'])
    get('#choices button').filter(has_text='18:00').click()
    for state in (False,True):
        stop.set_checked(state)
        expect(when).to_have_text('18:00')
        expect(get('#headline')).to_have_text('手选班次')
    mark('keep-explicit',['#departure-time','#berth','#headline','#warning'])
    get('#station').click()
    rows=get('#schedule tbody tr')
    expect(rows).to_have_count(6)
    expect(rows.first.locator('.state')).to_have_text('停航')
    expect(rows.nth(2).locator('.number')).to_have_text('8')
    get('#booked').click()
    expect(rows.first.locator('.original')).to_have_text('原订 72 座')
    expect(rows.nth(2).locator('.number')).to_have_text('112')
    expect(get('#board-notice')).to_contain_text('待改签数未知')
    mark('different-unit',['#measure','#board-notice','#schedule tbody tr:nth-child(3)'])
    get('#passenger').click()
    expect(when).to_have_text('18:00')
    get('#choices button').filter(has_text='下一班').click()
    stop.uncheck()
    expect(when).to_have_text('16:40')
    mark('resume-follow',['#departure-time','#berth','#headline'])
def fare():
    load('bootstrap/booking.html')
    get('#qy-type').select_option('family')
    get('#qy-cabin').check()
    get('#qy-storage').check()
    get('#qy-cycle').check()
    expect(get('#total')).to_have_text('¥ 47')
    get('#qy-type').select_option('child')
    expect(get('#area')).to_have_text('客舱')
    expect(get('#qy-extra-cost')).to_have_text('附加费 ¥ 11')
    expect(get('#total')).to_have_text('¥ 23')
    expect(get('#compact')).to_have_text('¥ 23')
    mark('recompute',['#fare-name','#area','#storage','#cycle','#total'])
    get('.reset').click()
    expect(get('#qy-type')).to_be_focused()
    expect(get('#total')).to_have_text('¥ 24')
    expect(get('#qy-zone')).to_have_text('已选甲板')
    expect(get('#qy-extra-cost')).to_have_text('附加费 ¥ 0')
    mark('explicit-reset',['#fare-name','#area','#storage','#cycle','#total'])
with sync_playwright() as p:
    browser=p.chromium.launch(channel=channel,headless=True)
    proof['version']=browser.version
    page=browser.new_page(locale='zh-CN',offline=True,reduced_motion='reduce')
    page.set_default_timeout(4800)
    page.on('pageerror',lambda e:proof['errors'].append(str(e)[:150]))
    page.on('request',lambda r:proof['errors'].append(r.url[:130]) if not r.url.startswith(('file:','data:')) else None)
    get=page.locator
    try:
        for width,height in [(1280,800),(390,844)]:
            page.set_viewport_size(dict(width=width,height=height))
            for scenario in (museum,ferry,fare):
                scenario()
                print(width,scenario.__name__,'OK')
        assert len(proof['cases'])==16 and not proof['errors']
        proof['completed']=True
    finally:
        (out/'result.json').write_text(json.dumps(proof,ensure_ascii=False,indent=2),encoding='utf8')
        browser.close()
