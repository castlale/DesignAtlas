# 植物图谱 · 13 份设计材料

[打开离线图册](index.html)　／　[版本、原件摘要和来源](sources.json)

浏览器可直接打开 `index.html`。窄屏用顶部选择器换页。打开每页的「取用当前示例」，文字会随试样参数更新。系统拒绝剪贴板写入时，页面会选中代码以便手动复制。许可在每个示例底部，随实现保留。图册中的 13 项包括 9 个技术试样和 4 张原作，不把一组颜色或每个图标分开计数。

| 材料 | 适合先试什么 | 取用范围 |
| --- | --- | --- |
| [卷瓣百合](index.html#lily) · [黄花与鳞茎](index.html#amaryllis) · [紫红花序](index.html#limodorum) · [月季](index.html#rose) | 同一张图先看局部再看全幅。核对从花到鳞茎的距离是否还能读懂。 | [四张原始网页尺寸 JPEG](art/)，保留馆藏编号、标题与原始说明入口。 |
| [Noto Serif SC](index.html#noto-serif-sc) · [Noto Sans SC](index.html#noto-sans-sc) | 把同一句标题换少量字重，使弯折、留白和标点仍可辨。 | 演示使用改名为 Florilegium 的字形子集。任意正文请从完整包的 `full-fonts` 引入相应家族的 `index.css`，保留同级 `files` 和许可。 |
| [Fraunces](index.html#fraunces) · [Space Grotesk](index.html#space-grotesk) | 排副题、英文与日期，分别调整字号、字重。 | 试样提供拉丁范围，Fraunces 含斜体。包内另有完整的上游网页字库。 |
| [Lucide](index.html#lucide) | 56 枚 SVG 在目标尺寸下检查轮廓空隙，调整描边。 | 可取当前图标，配套 [SVG 目录](vendor/lucide-static/) 保留原件与版权说明。 |
| [Radix Colors](index.html#radix-colors) | 切换 31 组明暗色系，各选一档文字色与同组底色比较。 | 取 12 阶 sRGB 色值或[全部 744 个值](vendor/radix-ui-colors/srgb.json)。对照[普通文本对比度](https://www.w3.org/WAI/WCAG22/Understanding/contrast-minimum.html)。 |
| [Patternomaly](index.html#patternomaly) | 21 种可重复纹理，用色或灰度对比。 | 复制代码直接得到带 PNG 的平铺背景。 |
| [Motion](index.html#motion-animate) | 改持续时间、连续展开收起、切换减弱动态效果。 | 先引入 [motion.js](vendor/motion/motion.js)。图版与代码分开，示例不复制图像。 |
| [Vueform Multiselect](index.html#vue-multiselect) | 检索、多选、上限、空结果、清除。 | 代码依赖相对路径下的 Vue 3 运行时、选择器和 CSS。在完整包根目录保存后运行。 |

## 动效试样的修订

首版在开合途中启用减弱动态效果，图注可能停留在半透明。修订版让同一数值控制位移与透明度，每次点击都从当前画面接续，只有最后一次操作可写入。调到 940 ms，展开后连续收起、展开两次，立刻勾选减弱动态效果，图注应清楚可读。试样旁保留百合全幅，取用的代码不带图像。

## 使用与归属

图版来自克利夫兰艺术博物馆。[2020.164](https://www.clevelandart.org/art/2020.164)、[1955.322](https://www.clevelandart.org/art/1955.322)、[1955.326](https://www.clevelandart.org/art/1955.326)、[1943.138](https://www.clevelandart.org/art/1943.138) 的 [Open Access API](https://openaccess-api.clevelandart.org/) 记录均标注 CC0。页面「观察局部」只改变容器中的显示位置，不改动原件。图版中文短名用于查找，不作为植物学鉴定。

字体取自 [Fontsource](https://fontsource.org/)，使用 SIL OFL 1.1。试样删去无关字形，中文派生字库改用独立名称。字体权利和限制仍按各自原文。Lucide 采用 ISC，源于 Feather 的部分另有 MIT 说明。Radix Colors、Motion、Patternomaly、Vue 和 Vueform Multiselect 的原许可随 [vendor](vendor/) 保留。封装的例题、交互和测试由本项目编写。使用与再分发前核对具体版本、所选文件及对应条款。

## 离线复验

`python -B build.py --check` 校验由模板生成的图册和单页。`prepare.py` 按 `sources.json` 验证原始归档和图像后提取素材。如需重制中文试样，还需 FontTools 和 Brotli。保留有差异的现存文件，先在干净副本核对差异。

从仓库根运行 `python -B examples/materials/tests/verify.py .local/materials-check msedge examples/materials`。每次使用新的输出目录。测试使用 Playwright 的离线浏览器，检查选项、真实字体加载、换页与返回、窄屏、复制字符串和来源。没有写入操作系统剪贴板。
