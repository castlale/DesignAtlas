# Bootstrap 5.3.9 中文组件图册

[打开图册](index.html) · [试算单程票价](booking.html) · [上游下载说明](https://getbootstrap.com/docs/5.3/getting-started/download/)

这套 Web 示例使用 Bootstrap 的原版样式与 JavaScript。36 项覆盖官方 Components 栏的 24 个主题，另含 11 个表单控件或用法和 1 个表格。字段校验、浮动标签等属于用法。不要把 36 理解为 36 个不同的 JavaScript 插件。青屿轮渡、票价和班次均为演示，数据只在本页变化。

## 第一次使用

1. 在浏览器打开 [index.html](index.html)。可按「改签」「浮层」「表单」等任务或中英文名搜索。试用区下方有一个可检验的动作和适用边界。
2. 在「代码」中选择「复制完整 HTML」，按 UTF-8 保存即可离线单独运行。浏览器拒绝剪贴板操作时，选中代码后用 Ctrl+C。图册、独立页均无需联网。点开外部文档才会离开本地。
3. 已有项目可从下表取片段，或者从图册「复制片段」。先引入一次样式和含 Popper 的 bundle，再把片段放进页面。片段里如果有脚本也要保留。压缩包内的 `starter.html` 给出一个最小起点，`standalone/` 则包含 36 份可单独带走的完整网页。

```html
<link rel="stylesheet" href="vendor/bootstrap.min.css">
<script src="vendor/bootstrap.bundle.min.js"></script>
<!-- 放入所需片段。按所在目录调整 vendor 路径。 -->
```

同一片段在一页内重复使用时，要同时改 `id`、关联选择器、`for`、`aria-*` 以及单选组 `name`。框架项目要把事件和初始化移到组件挂载阶段，卸载时清理实例。单纯写入 `innerHTML` 可能不执行脚本。对限制内联脚本的项目，按原有安全策略拆分脚本并单独测试。

## 组合一次给谁看

[单程票价试算](booking.html)直接使用下表的 25、26、27。票种决定基础价，乘船区域只影响说明，两项附加服务独立计费。三种输入放在左边，账单持续可见，窄屏保留底部合计。选择亲子票、客舱以及两项服务，合计应为 47 元。只改为甲板时价格不变。点击「重新选择」应回到成人票、甲板和 24 元。

票价变化需要持续对照，账单因此留在页面上。弹窗只在[改签确认](index.html#modal)这种需要一次明确决定的情境下出现。一次展示全部组件会妨碍这两项任务。

## 36 项速查

### 浏览与定位

| 序号 | 试用 | 可复制片段 | 官方说明 |
|---:|---|---|---|
| 01 | [导航栏](index.html#navbar) | [navbar.html](snippets/navbar.html) | [Navbar](https://getbootstrap.com/docs/5.3/components/navbar/) |
| 02 | [面包屑](index.html#breadcrumb) | [breadcrumb.html](snippets/breadcrumb.html) | [Breadcrumb](https://getbootstrap.com/docs/5.3/components/breadcrumb/) |
| 03 | [标签页](index.html#navs-tabs) | [navs-tabs.html](snippets/navs-tabs.html) | [Tabs](https://getbootstrap.com/docs/5.3/components/navs-tabs/) |
| 04 | [分页](index.html#pagination) | [pagination.html](snippets/pagination.html) | [Pagination](https://getbootstrap.com/docs/5.3/components/pagination/) |
| 05 | [滚动监听](index.html#scrollspy) | [scrollspy.html](snippets/scrollspy.html) | [Scrollspy](https://getbootstrap.com/docs/5.3/components/scrollspy/) |
| 06 | [侧滑抽屉](index.html#offcanvas) | [offcanvas.html](snippets/offcanvas.html) | [Offcanvas](https://getbootstrap.com/docs/5.3/components/offcanvas/) |

### 查阅与比较

| 序号 | 试用 | 可复制片段 | 官方说明 |
|---:|---|---|---|
| 07 | [手风琴](index.html#accordion) | [accordion.html](snippets/accordion.html) | [Accordion](https://getbootstrap.com/docs/5.3/components/accordion/) |
| 08 | [折叠详情](index.html#collapse) | [collapse.html](snippets/collapse.html) | [Collapse](https://getbootstrap.com/docs/5.3/components/collapse/) |
| 09 | [内容卡片](index.html#card) | [card.html](snippets/card.html) | [Card](https://getbootstrap.com/docs/5.3/components/card/) |
| 10 | [轮播](index.html#carousel) | [carousel.html](snippets/carousel.html) | [Carousel](https://getbootstrap.com/docs/5.3/components/carousel/) |
| 11 | [列表组](index.html#list-group) | [list-group.html](snippets/list-group.html) | [List group](https://getbootstrap.com/docs/5.3/components/list-group/) |
| 12 | [数据表格](index.html#tables) | [tables.html](snippets/tables.html) | [Table](https://getbootstrap.com/docs/5.3/content/tables/) |

### 操作与确认

| 序号 | 试用 | 可复制片段 | 官方说明 |
|---:|---|---|---|
| 13 | [按钮](index.html#buttons) | [buttons.html](snippets/buttons.html) | [Button](https://getbootstrap.com/docs/5.3/components/buttons/) |
| 14 | [下拉菜单](index.html#dropdowns) | [dropdowns.html](snippets/dropdowns.html) | [Dropdown](https://getbootstrap.com/docs/5.3/components/dropdowns/) |
| 15 | [模态对话框](index.html#modal) | [modal.html](snippets/modal.html) | [Modal](https://getbootstrap.com/docs/5.3/components/modal/) |
| 16 | [关闭按钮](index.html#close-button) | [close-button.html](snippets/close-button.html) | [Close button](https://getbootstrap.com/docs/5.3/components/close-button/) |
| 17 | [气泡说明](index.html#popovers) | [popovers.html](snippets/popovers.html) | [Popover](https://getbootstrap.com/docs/5.3/components/popovers/) |
| 18 | [工具提示](index.html#tooltips) | [tooltips.html](snippets/tooltips.html) | [Tooltip](https://getbootstrap.com/docs/5.3/components/tooltips/) |

### 填写与提交

| 序号 | 试用 | 可复制片段 | 官方说明 |
|---:|---|---|---|
| 19 | [文本输入框](index.html#input) | [input.html](snippets/input.html) | [Text input](https://getbootstrap.com/docs/5.3/forms/form-control/#example) |
| 20 | [建议输入框](index.html#datalist) | [datalist.html](snippets/datalist.html) | [Datalist](https://getbootstrap.com/docs/5.3/forms/form-control/#datalists) |
| 21 | [文件选择器](index.html#file) | [file.html](snippets/file.html) | [File input](https://getbootstrap.com/docs/5.3/forms/form-control/#file-input) |
| 22 | [输入组合](index.html#input-group) | [input-group.html](snippets/input-group.html) | [Input group](https://getbootstrap.com/docs/5.3/forms/input-group/) |
| 23 | [浮动标签](index.html#floating-labels) | [floating-labels.html](snippets/floating-labels.html) | [Floating labels](https://getbootstrap.com/docs/5.3/forms/floating-labels/) |
| 24 | [字段校验](index.html#validation) | [validation.html](snippets/validation.html) | [Validation](https://getbootstrap.com/docs/5.3/forms/validation/#server-side) |

### 选择与调节

| 序号 | 试用 | 可复制片段 | 官方说明 |
|---:|---|---|---|
| 25 | [选择框](index.html#select) | [select.html](snippets/select.html) | [Select](https://getbootstrap.com/docs/5.3/forms/select/) |
| 26 | [复选框](index.html#checkbox) | [checkbox.html](snippets/checkbox.html) | [Checkbox](https://getbootstrap.com/docs/5.3/forms/checks-radios/#checks) |
| 27 | [单选框](index.html#radio) | [radio.html](snippets/radio.html) | [Radio](https://getbootstrap.com/docs/5.3/forms/checks-radios/#radios) |
| 28 | [开关](index.html#switch) | [switch.html](snippets/switch.html) | [Switch](https://getbootstrap.com/docs/5.3/forms/checks-radios/#switches) |
| 29 | [范围滑杆](index.html#range) | [range.html](snippets/range.html) | [Range](https://getbootstrap.com/docs/5.3/forms/range/) |
| 30 | [按钮组](index.html#button-group) | [button-group.html](snippets/button-group.html) | [Button group](https://getbootstrap.com/docs/5.3/components/button-group/) |

### 状态与反馈

| 序号 | 试用 | 可复制片段 | 官方说明 |
|---:|---|---|---|
| 31 | [警示条](index.html#alerts) | [alerts.html](snippets/alerts.html) | [Alert](https://getbootstrap.com/docs/5.3/components/alerts/) |
| 32 | [徽章](index.html#badge) | [badge.html](snippets/badge.html) | [Badge](https://getbootstrap.com/docs/5.3/components/badge/) |
| 33 | [骨架屏](index.html#placeholders) | [placeholders.html](snippets/placeholders.html) | [Placeholder](https://getbootstrap.com/docs/5.3/components/placeholders/) |
| 34 | [进度条](index.html#progress) | [progress.html](snippets/progress.html) | [Progress](https://getbootstrap.com/docs/5.3/components/progress/) |
| 35 | [加载指示器](index.html#spinners) | [spinners.html](snippets/spinners.html) | [Spinner](https://getbootstrap.com/docs/5.3/components/spinners/) |
| 36 | [轻提示](index.html#toasts) | [toasts.html](snippets/toasts.html) | [Toast](https://getbootstrap.com/docs/5.3/components/toasts/) |

## 来源和改造边界

- [Bootstrap 5.3.9](https://github.com/twbs/bootstrap/releases/tag/v5.3.9) 的 `bootstrap.min.css` 和 `bootstrap.bundle.min.js` 保存在 [vendor](vendor/)。版本及内容按官网公布的 SHA-384 校验，独立页内嵌时去掉结尾的源码映射引用。Bundle 内含 [Popper 2.11.8](https://www.npmjs.com/package/@popperjs/core/v/2.11.8)。离线包如附 `upstream/`，其中是两个按 npm SHA-512 验证的原始发布包，无需安装。
- [Bootstrap MIT 原文](vendor/LICENSE-bootstrap.txt) 和 [Popper MIT 原文](vendor/LICENSE-popper.txt) 随包保存，完整 HTML 内亦含原文。复制、修改、分发依赖时保留版权和许可说明，详见[官方许可说明](https://getbootstrap.com/docs/5.3/about/license/)。图册封面与中文业务示例由本项目添加，未将上游文档或第三方品牌素材打包成模板。
- 样式、弹窗、抽屉、轮播、气泡等由 Bootstrap 提供。票价计算、数据排序、示例数据、状态文案、末端 Tab 焦点处理等由示例实现。真实业务须接入自己的数据和校验。对话框、浮层、读屏、颜色对比及减少动态效果仍应在目标项目复测。
- 组件库是候选工具。换到原生 Windows、React、演示文稿或印刷场景时，保留判断依据，按目标平台重选实现，不把整套 Bootstrap 强行带入。

## 在源项目复验

在仓库根目录运行 `python -B examples/bootstrap/build.py --check` 复核图册、片段和依赖。更新后省略 `--check` 重建，`--zip 新文件.zip` 可另行打包。测试脚本需要 Python 3.12 以上、Playwright 和本机 Chrome 或 Edge。对每个模式使用新的输出目录。

```powershell
python -B -X utf8 examples/bootstrap/tests/verify.py .local/check-gallery gallery
python -B -X utf8 examples/bootstrap/tests/verify.py .local/check-standalone standalone --browser chrome
python -B -X utf8 examples/bootstrap/tests/verify.py .local/check-combined combined
python -B -X utf8 examples/bootstrap/tests/verify.py .local/check-layout layout
python -B -X utf8 examples/bootstrap/tests/verify.py .local/check-fare booking
```

在仓库根目录用 `python -B -X utf8 desktop/find_references.py resource/bootstrap-modal --kind assets` 可直接找到弹窗的官方来源、图册定位与片段路径。其他项目按同一格式将 `modal` 换成表内的片段文件名主体即可。
