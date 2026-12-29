# Design Atlas Reader · Windows 阅读版 0.7.0

[项目首页](../../README.zh-CN.md)　／　[设计总纲](../../DESIGN.md)　／　[资源与方法](../../kit/resources/README.md)　／　[旧工作台](../README.md)

这个窗口用来读研究和看素材。打开 `DesignAtlas.Reader.exe` 后可以从以下四个位置开始。设计评审和改稿都在原会话进行。

| 想做什么 | 怎样看 |
| --- | --- |
| 看一组作品 | 进「专题图录」。缩图选作品，左右箭头顺读。「读专题长文」进入正文。按「放大图版」或点图，再按 Esc 回到刚才的入口。长文结尾的「回到图版」保留图号。 |
| 看某天的观察 | 进「每日研究」，按日期选文章。点击有下划线的出处，用默认浏览器打开相应网站。 |
| 看研究怎样落到设计 | 进「阶段成果与试用」。在「青屿轮渡」勾选模拟停航，切换乘客与站务。返回同一张表，检查停航、泊位与余位，再读纸面公告。虚构数据仅供演示。 |
| 看资料库 | 进「Eagle 素材」，按文件夹、名称、标签或注释找。图版上的按钮属于图像，点击只会放大。已核对的组件或试样直接显示效果，可点「资料与源码」查看。其他文件按格式显示原件或只读文本。 |
| 试用具体组件 | 在「阶段成果与试用」搜索 Bootstrap，打开[36 项图册](../../examples/bootstrap/README.md)。在「Eagle 素材」中选中同版的单项 HTML，直接试用，点「资料与源码」取用片段，原筛选不变。 |

在「阶段成果与试用」输入「百合」，从[花期之外](../../examples/florilegium/README.md)进入图录、招贴和场次表。把周六 15:30 的人数从 1 调到 3，再切到另一版，检查重选提示、图版和余位。从文章打开案例时，「返回原文」旁保留来处，按它恢复筛选、段落和原链接焦点。直接选择案例时没有原文入口。

在「阶段成果与试用」搜索「动效」，打开[设计材料](../../examples/materials/README.md)。滑动持续时间，连续展开、收起百合图注，再试减弱动态效果。配图来自内置图版，复制示例时只取代码。若 Eagle 已收藏完整的同版试样，也能在「Eagle 素材」按中文标签找到。切换图版、颜色、字重和纹理时，「取用当前示例」随参数更新。

在阅读器界面中，Ctrl+F 定位搜索，回车到列表，Esc 清空正在输入的搜索或退出当前预览。F5 重新读当前资料。图片放大后可以在「适应窗口」和「放大至 2 倍」间切换，倍数相对适应窗口的尺寸计算。窗口内切换栏目会记住上次的筛选与条目。关闭程序即结束本次阅读，不写回选稿记录。

网页未能显示时，可点「重新加载」。看内置案例时，也可以先看下方的「查看设计思路」或回到打开案例的文章。Eagle 的 HTML 预览可以退回源码。专题、日稿和文字研究不依赖网页运行时。

## 从两个入口看同一张公告

在「阶段成果与试用」里搜索「停航」，从「候船看下一班，站务要看哪几班？」打开停航公告。按 Esc，搜索词仍在，键盘焦点应回到正文里的公告链接。若本机还收录了同一题材的阶段文章，再从文章下半部打开同一份公告。返回时检查链接是否仍在视野里。两个入口应各自返回，不能单凭公告编号选择去向。

这个细节对应[组合方法](../../kit/resources/README.md#一种方法换到另一种产品)中的 `pattern/return-to-trigger`。参考 [W3C 对关闭对话框后焦点的说明](https://www.w3.org/WAI/ARIA/apg/patterns/dialog-modal/)，这里只借用返回关系。阅读页没有声明自己是模态对话框。

## 本地构建

Windows x64 需要 .NET 10 桌面运行时。构建时用 .NET 10 SDK。网页示例另需 [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)。在仓库根目录运行，使用尚不存在的输出目录。

```powershell
dotnet publish desktop/Reader/DesignAtlas.Reader.csproj -c Release --self-contained false -o .local/reader-070
& .\.local\reader-070\DesignAtlas.Reader.exe
```

完整保留发布目录的依赖、`runtimes` 和 `licenses`。后者收录 WebView2、Bootstrap、Popper 以及材料的来源和许可。阅读器与 `DesignAtlas.exe` 及原工作区分开。WebView2 运行时数据单独放在 `%LOCALAPPDATA%\DesignAtlas.Reader\WebView2`。程序不创建同步、调度或评审任务。

## 哪些内容会出现

- 在仓库内用标准工具构建时，程序从项目的 `.local` 读取本机研究。发布目录放在项目 `.local` 下也能识别。其余安装从可执行文件旁的 `library` 读取同一结构。没有本机资料时可直接体验程序附带的[交互案例](../../examples/crossing/index.html)、[纸面公告](../../examples/crossing/print/index.html)与[组合方法](../../kit/resources/patterns.json)。
- 专题读取已接入的正式编号及其本机图版。日稿仅列出 `daily-synced` 中日期、正文和回读摘要相符的版本。未核实的暂存日稿、试刊、项目复盘、待选稿和私人偏好不放在阅读列表。
- 阶段文章由研究者明确放入资料目录下的 `reader-studies`。例名为 `2026-01-15-reading-order.md`，日期后用小写英文、数字及连字符，文件上限 128,000 字节。UTF-8 首行写 `# 标题`，其后为正文，支持小标题、列表和 HTTPS 出处。窗口不按任意路径加载本地文档。只有约定的内置案例可以从文章直接跳入。
- 本机 Eagle 只接入「设计素材」库下的 Design Atlas 分区。按用户文件夹下的 `Agent_Projects/Eagle/设计素材.library` 定位，使用[官方当前库接口](https://api.eagle.cool/library/info)核对正在运行的 Eagle。Eagle 关闭时可读原位置的本机资料。连接变化、切到其他库或无法核实当前库时停止新的预览，切回后按 F5。此处的读取结果与正式同步回执分开。
- 文件夹范围为 Design Atlas 下面直接挂接的三位编号专题、每日研究、资源、设计资源和已有的设计元件目录。离线归属判断会枚举库内条目元数据，限 20,000 个目录。只有全部归属都允许的项目才读取原件。同一项只显示一次，优先列在每日研究，其次按目录名降序选取。嵌套目录、混合归属或无法识别的条目暂不显示。
- 没有驻留的库监听器。窗口内已展示的资料要在刷新时才重新核对。索引阶段核对元数据和文件属性，实际读取后在当前会话比对内容摘要。首次打开前若被替换为同长度并保留相同时间的文件，不能据此确认真伪。

## 效果预览的边界

| 素材 | 打开方式 |
| --- | --- |
| PNG、JPEG、WebP、GIF | 从原件解码静态图或首帧。缩图也从当前原件生成。单文件不超过 24 MiB，最多 2400 万像素，单边不超过 12,288 px。超大图可能按显示尺寸缩放。 |
| TXT、Markdown | 作为文字阅读。识别到的本机路径作遮挡，复杂格式可能退回只读文本。 |
| HTML、HTM | 先读文本。点击预览后，单文件中的内联样式和 CSS 动画可显示。可以滚动长页面。隔离框架与[非交互内容属性](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Global_attributes/inert)限制脚本、外部资源、表单和文内点击。需要外部依赖的作品可能不完整。 |
| 与内置案例全文一致的 HTML | 统一换行后逐字匹配，仅加载程序随附副本。脚本只在内置展览、交互船期、试算、Bootstrap 图册和组件、材料试样中启用。纸面告示禁用脚本。标签只影响查找和分类。重名、同扩展名或片段相同均不构成匹配。 |
| JS、CSS、JSON、SVG、XAML | 显示只读文本。没有上下文的代码片段不能推断为完整效果。 |

同名文件按列表顺序标出序号与文件大小。仅有一个旧版兼容项。Motion 首版按统一换行后的全文长度与 SHA-256 核对，阅读器显示「修订试样」。修订版用同一个数值驱动位移与透明度，快速开合后启用减弱动态效果也能停在指定状态。原件源码保持原样，复制修订版请使用「取用当前示例」。

文本文件上限 1 MiB。包装后达到 2 MiB 的 HTML 不进入预览。只有阅读器外层的来源链接可由用户主动打开。内嵌页禁用宿主对象、网页消息、下载、权限请求和后续导航。参考 [WebView2 安全建议](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/security)、[iframe 隔离规则](https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/iframe)和 [WPF Fluent 主题](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/whats-new/net90)。

## 独立验证

调试检查只接受新的、目录名以 `reader-test-` 开头的输出目录。普通模式生成隔离样本。只有本机具有已核验的研究、图版和指定 Eagle 库时才执行 `--live`。

```powershell
dotnet build desktop/Reader/DesignAtlas.Reader.csproj -c Debug
& .\desktop\Reader\bin\Debug\net10.0-windows\DesignAtlas.Reader.exe --check-reader .local/reader-test-demo
& .\desktop\Reader\bin\Debug\net10.0-windows\DesignAtlas.Reader.exe --check-reader .local/reader-test-real --live
```

检查记录在 `checks.log`。完整窗口图取自 WPF 渲染树，网页区域按其实际边界合入同一时刻的 WebView2 预览，并保留网页原帧。测试向本程序窗口发送[命中测试消息](https://learn.microsoft.com/en-us/windows/win32/inputdev/wm-nchittest)，通过自动化操作按钮、路由按键并核对逻辑焦点。它不能替代真实鼠标拖动、跨屏缩放、读屏或真人试用。发布构建没有测试写入入口。
