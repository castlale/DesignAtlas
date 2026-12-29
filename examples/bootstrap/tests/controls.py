"""Interaction checks shared by the catalog, individual files and the combined host."""
import base64
from playwright.sync_api import expect

def check_item(page, name):
    get = page.locator
    click = lambda selector: get(selector).first.click()
    press = page.keyboard.press
    def has(selector, text):
        expect(get(selector)).to_contain_text(text, timeout=2100)
    def visible(selector): expect(get(selector)).to_be_visible(timeout=2300)
    def hidden(selector): expect(get(selector)).to_be_hidden(timeout=2300)
    def settle(): page.wait_for_timeout(420)
    def value(selector, text): expect(get(selector)).to_have_value(text, timeout=1300)
    if name == "navbar":
        if get('.navbar-toggler').is_visible():
            click('.navbar-toggler')
            get('#qy-nav.show').wait_for()
        click('#qy-nav button:nth-child(2)')
        has('#qy-desk','120 米')
        expect(get('#qy-nav [aria-current=page]')).to_have_text('到站指南')
        if get('.navbar-toggler').is_visible(): hidden('#qy-nav')
    elif name == "breadcrumb":
        click('#qy-crumbs button:has-text("北岸")')
        has('#qy-harbour','3 个停靠站')
        expect(get('#qy-crumbs li')).to_have_count(2)
        click('#qy-detail')
        has('#qy-harbour','5 分钟')
        expect(get('#qy-crumbs [aria-current=page]')).to_have_text('白鹭湾')
    elif name == "navs-tabs":
        click('#qy-bag-tab')
        visible('#qy-bag')
        hidden('#qy-pass')
        press('ArrowLeft')
        visible('#qy-pass')
        expect(get('#qy-pass-tab')).to_be_focused()
    elif name == "pagination":
        click('#qy-pager li:nth-child(4) button')
        has('#qy-times','18:20')
        expect(get('#qy-pager li:last-child button')).to_be_disabled()
        click('#qy-pager li:first-child button')
        has('#qy-times','17:20')
    elif name == "scrollspy":
        get('#qy-sections').focus()
        press('End')
        expect(get('#qy-guide a.active')).to_have_text('登船',timeout=2500)
        click('#qy-guide a:first-child')
        expect(get('#qy-guide a.active')).to_have_text('抵达',timeout=2500)
        assert page.url.split('#')[-1]!='qy-arrive'
    elif name == "offcanvas":
        launch = '[data-bs-target="#qy-filter"]'
        click(launch)
        get('#qy-filter.show:not(.showing)').wait_for()
        get('#qy-apply').focus()
        press('Tab')
        expect(get('#qy-filter .btn-close')).to_be_focused()
        click('#qy-free')
        press('Escape')
        hidden('#qy-filter')
        has('#qy-ships','已满')
        expect(get(launch)).to_be_focused()
        click(launch)
        get('#qy-filter.show:not(.showing)').wait_for()
        expect(get('#qy-free')).not_to_be_checked()
        click('#qy-free')
        click('#qy-apply')
        hidden('#qy-filter')
        expect(get('#qy-ships')).to_have_text('17:00 余 9 位')
    elif name == "accordion":
        click('[data-bs-target="#qy-bike"]')
        get('#qy-bike.show').wait_for()
        has('#qy-bike','托运牌')
        hidden('#qy-passport')
        click('[data-bs-target="#qy-change"]')
        get('#qy-change.show').wait_for()
        hidden('#qy-bike')
    elif name == 'collapse':
        click('[data-bs-target="#qy-fare"]')
        get('#qy-fare.show').wait_for()
        has('#qy-fare','24')
        has('#qy-fare','12')
        click('[data-bs-target="#qy-fare"]')
        hidden('#qy-fare')
    elif name == 'card':
        click('#qy-save')
        has('#qy-saved','已收藏')
        click('#qy-save')
        has('#qy-saved','已取消')
    elif name == 'carousel':
        click('[data-bs-target="#qy-tour"][data-bs-slide="next"]')
        has('#qy-tour .carousel-item.active','候船厅')
        press('ArrowLeft')
        has('#qy-tour .carousel-item.active','西门')
    elif name == 'list-group':
        click('#qy-gates button:nth-child(2)')
        has('#qy-walk','托运台')
        has('#qy-gates .active','260 米')
        expect(get('#qy-gates [aria-pressed=true]')).to_have_count(1)
    elif name == 'tables':
        def rows():
            return get('#qy-sailings tbody tr').evaluate_all("rs=>rs.map(r=>[r.cells[0].textContent,Number(r.cells[2].textContent)])")
        order=[['17:00',9],['16:40',74],['17:20',123]]
        click('#qy-sort')
        assert rows()==order,rows()
        press('Enter')
        assert rows()==list(reversed(order)),rows()
    elif name == 'buttons':
        click('#qy-notify')
        has('#qy-reminder','提前 5 分钟')
        press('Space')
        has('#qy-reminder','已关闭')
        expect(get('#qy-notify')).to_have_attribute('aria-pressed','false')
    elif name == 'dropdowns':
        click('[data-bs-toggle=dropdown]')
        visible('#qy-ticket-actions')
        for _ in range(3):press('ArrowDown')
        press('Enter')
        hidden('#qy-ticket-actions')
        has('#qy-ticket-text','站务台')
        expect(get('[data-bs-toggle=dropdown]')).to_be_focused()
    elif name == 'modal':
        click('#qy-change-ticket')
        get('#qy-confirm.show').wait_for()
        expect(get('#qy-confirm')).to_be_focused()
        press('Shift+Tab')
        expect(get('#qy-accept')).to_be_focused()
        press('Tab')
        expect(get('#qy-confirm .btn-close')).to_be_focused()
        press('Escape')
        hidden('#qy-confirm')
        has('#qy-ticket','16:40')
        expect(get('#qy-change-ticket')).to_be_focused()
        press('Enter')
        expect(get('#qy-confirm')).to_be_focused()
        click('#qy-accept')
        hidden('#qy-confirm')
        has('#qy-ticket','17:00 · 2 号')
        expect(get('#qy-ticket')).to_be_focused()
    elif name == 'close-button':
        click('#qy-tips button')
        hidden('#qy-tips div:first-child')
        visible('#qy-tips div:last-child')
        click('#qy-restore')
        visible('#qy-tips div:first-child')
        expect(get('#qy-tips button').first).to_be_focused()
    elif name == 'popovers':
        click('#qy-combo')
        has('.popover-body','南岛线')
        press('Escape')
        hidden('.popover')
    elif name == 'tooltips':
        get('#qy-seats button').first.focus()
        has('.tooltip-inner','左舷')
        press('Escape')
        hidden('.tooltip')
        click('#qy-seats button:last-child')
        has('#qy-choice','A2')
    elif name == 'input':
        get('#qy-sign').fill('北堤接站')
        has('#qy-length','4 / 16')
        get('#qy-sign').fill('')
        has('#qy-length','0 / 16')
    elif name == 'datalist':
        expect(get('#qy-suggest option')).to_have_count(3)
        get('#qy-stop').fill('新地点<自填>')
        has('#qy-pickup','新地点<自填>')
        assert not get('#qy-pickup *').count()
    elif name == 'file':
        png=base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFgAI/xiVrLAAAAABJRU5ErkJggg==")
        get('#qy-photo').set_input_files({'name':'small-sample.png','mimeType':'image/png','buffer':png})
        has('#qy-filename','small-sample.png')
        has('#qy-filename','1 KiB')
        click('#qy-remove')
        has('#qy-filename','尚未选择')
        expect(get('#qy-remove')).to_be_disabled()
    elif name == 'input-group':
        get('#qy-hours').fill('3')
        has('#qy-cost','9 元')
        get('#qy-hours').fill('14')
        has('#qy-cost','请输入')
    elif name == 'floating-labels':
        value('#qy-code','BW-1672')
        label=get('[for=qy-code]')
        get('#qy-code').fill('')
        press('Tab')
        settle()
        assert label.evaluate("e=>getComputedStyle(e).transform")=='none'
        get('#qy-code').fill('XA-666')
        settle()
        assert label.evaluate("e=>getComputedStyle(e).transform")!='none'
    elif name == 'validation':
        get('#qy-number').fill('12')
        press('Enter')
        has('#qy-check-text','4 位数字')
        expect(get('#qy-number')).to_be_focused()
        value('#qy-number','12')
        get('#qy-number').fill('2468')
        press('Enter')
        has('#qy-check-text','格式正确')
        expect(get('#qy-number')).to_have_attribute('aria-invalid','false')
    elif name == 'select':
        get('#qy-type').select_option('child')
        has('#qy-price','12')
        get('#qy-type').select_option('family')
        has('#qy-price','1 大 1 小')
    elif name == 'checkbox':
        click('#qy-storage')
        click('#qy-cycle')
        has('#qy-extra-cost','11')
        click('#qy-storage')
        has('#qy-extra-cost','8')
    elif name == 'radio':
        click('#qy-cabin')
        has('#qy-zone','客舱')
        press('ArrowUp')
        has('#qy-zone','甲板')
    elif name == 'switch':
        click('#qy-show-arrival')
        hidden('#qy-arrival')
        press('Space')
        visible('#qy-arrival')
    elif name == 'range':
        get('#qy-margin').focus()
        press('ArrowRight')
        has('#qy-leave','16:20')
        press('End')
        has('#qy-leave','16:10')
    elif name == 'button-group':
        click('label[for=qy-pm]')
        has('#qy-shift-times','18:20')
        click('label[for=qy-am]')
        has('#qy-shift-times','07:30')
    elif name == 'alerts':
        click('#qy-notices .btn-close')
        hidden('#qy-notices .alert')
        expect(get('#qy-replay')).to_be_focused()
        click('#qy-replay')
        has('#qy-notices','站务确认')
    elif name == 'badge':
        click('#qy-read')
        has('#qy-unread','2')
        click('#qy-all')
        has('#qy-unread','0')
        expect(get('#qy-read')).to_be_disabled()
    elif name == 'placeholders':
        button=get('#qy-fill')
        y=button.bounding_box()['y']
        button.click()
        has('#qy-loaded','余 12 位')
        visible('#qy-loaded')
        hidden('#qy-loading')
        assert abs(button.bounding_box()['y']-y)<1
        button.click()
        visible('#qy-loading')
    elif name == 'progress':
        for done in [2,3,4,0]:
            click('#qy-next-ticket')
            has('#qy-total',str(done)+' / 4')
            expect(get('#qy-log')).to_have_attribute('aria-valuenow',str(done))
            has('#qy-log .progress-bar',str(done*25)+'%')
    elif name == 'spinners':
        click('#qy-lookup')
        visible('#qy-lookup .spinner-border')
        expect(get('#qy-lookup')).to_be_disabled()
        has('#qy-result','余 9 位')
        hidden('#qy-lookup .spinner-border')
        expect(get('#qy-lookup')).to_be_enabled()
    elif name == 'toasts':
        click('#qy-pin')
        visible('#qy-feedback')
        has('#qy-feedback','已暂存')
        click('#qy-undo')
        hidden('#qy-feedback')
        expect(get('#qy-pin')).to_be_enabled()
        expect(get('#qy-pin')).to_be_focused()
    else:
        raise AssertionError('untested '+name)
