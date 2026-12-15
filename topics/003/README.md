# 003 · DaVinci Resolve

工具很多，为什么画面还在中心？从三层灰、对齐的数值和一条很细的选中线，读出专业软件的秩序。

[交互实验 · 面板明差](index.html) · [作品索引](index.json) · [设计图谱](../../docs/atlas.md)

下载单文件 HTML 后用浏览器打开。原创中文实验可离线操作。第三方界面保留出处和原图链接，点击才会联网。局部页和全图共用原图，位置按距左、距顶、宽、高的百分比标注。

## 先看画面，再找工具

看 Edit 图的上半部。沿水平方向，从左到右依次是素材区、两块预览、检查器。按 2880 像素宽图中约 x=691 和 x=2407 两条边界估算，三部分约占 24%、60%、16%。中央把两幅画并排，右栏只够放简短的参数。这个比例只描述这一张图。

换去 Cut、Color，内容区的几何关系改变很大，项目所在的顶边和模式所在的底边仍然可认。底部模式条高约 54 像素，不到这张图高度的 4%。工作区可以重排，找路的位置仍留在原处。

## 取色记录

Edit，2880 × 1620。顶边 #17181C（1900,18），次级工具条 #212226（470,62），素材面板 #28292E（385,745），预览周围 #191919（1980,164）。几层灰区分容器，画面的黑边另用接近中性的灰。

播放线局部 #F35142（2217,980），两块片段内部 #9FC615（1070,1060）和 #38694C（2277,1443）。细线说明位置，大色块帮助认出一段内容。后两色是这份项目画面的例子，不能推断为软件的全局语义。

## 放进自己的项目

选片工作台先给两张照片相同大小的视口，再排素材和参数。把三个容器的灰阶拉到一样，观察需要靠几条边线才能区分它们。调整时只改变背景明暗，保持文字、位置和选中线不动。

## 边界

窄屏下同时塞入三栏会牺牲看图面积，可以把低频属性收起。暗色环境适合在此检验照片的相对位置，用在长文阅读前还要分别验证字重和对比。下列局部功能图部分是官网编排的演示，不能据此认定所有控件同时存在。

## 图像与测量说明
Blackmagic Design 官网的完整界面和功能展示图。查阅于 2026-12-14。色值按原图左上角为零点，取压缩图中指定像素，限于这幅画面。文中的解释和试排是研读判断，未经过用户测试。

## 01　剪辑页 · Edit　哪一层灰离照片最近？

从左侧素材栏向右看，工具条稍暗，预览周围又暗一层。双预览合占约六成宽，右边只留给短标签和数值。画面周围没有大面积亮色，最亮的部分留给了影像。

**试排**　把工作台的几层灰调成一样，再看看工具区和画面区是否还容易分清。

[Blackmagic Design](https://www.blackmagicdesign.com/products/davinciresolve) · [查看原图](https://images.blackmagicdesign.com/images/products/davinciresolve/overview/onesolution/carousel/edit@2x.jpg?_v=1776043038)

## 02　快编页 · Cut　一长一短，两种尺度

横跨工作区的蓝色窄带只保留片段轮廓，下面一排则能看清每一帧的内容。两处细红线把大范围和局部关联起来，下方的图因此可以放得更大。

**试排**　为长图册增加一条全册缩略带，标出正在看的跨页。

[Blackmagic Design](https://www.blackmagicdesign.com/products/davinciresolve) · [查看原图](https://images.blackmagicdesign.com/images/products/davinciresolve/overview/onesolution/carousel/cut@2x.jpg?_v=1776043037)

## 03　调色页 · Color　颜色最丰富的地方在哪？

上方中央看画面，右边节点图用连线表示关系。下方色轮和右侧波形各有一块固定区域，邻近工具仍是灰的。彩色聚在需要读颜色的地方。

**试排**　给调色面板做灰阶草稿，只给真实色样、数据和当前焦点补色。

[Blackmagic Design](https://www.blackmagicdesign.com/products/davinciresolve) · [查看原图](https://images.blackmagicdesign.com/images/products/davinciresolve/overview/onesolution/carousel/color@2x.jpg?_v=1776043036)

## 04　素材池 · 缩略图　照片之间要隔多远？

两行缩略图之间只留一道暗缝。图像直接铺进等大的矩形，名称没有叠在照片中央。工具收在上边，网格符号比旁边的列表符号更亮。

**试排**　排一组明暗差异很大的照片，逐步收窄间距，找到相邻轮廓粘连的一刻。

[Blackmagic Design](https://www.blackmagicdesign.com/products/davinciresolve/edit/) · [查看原图](https://images.blackmagicdesign.com/images/products/davinciresolve/edit/import/import-lg.jpg?_v=1601358736)

## 05　检查器 · 参数　文字参差，数字整齐

右栏把分组名、数值框和末端小符号分成不同的竖列。组名粗，数值小，深色凹框给可改数字圈定位置。左上圆形放大镜是官网讲解标注。

**试排**　把参数换成长中文名，保持数值和复位符号的位置不随字数变化。

[Blackmagic Design](https://www.blackmagicdesign.com/products/davinciresolve/cut/) · [查看原图](https://images.blackmagicdesign.com/images/products/davinciresolve/cut/inspector/inspector-sm@2x.jpg?_v=1774496441)

## 06　关键帧 · 曲线　同一条线有几种身份？

片段外沿是一圈红，下面又有一根红曲线。前者紧贴矩形边界，后者落在坐标区，曲线上两个白圆点格外显眼。位置和形状让相近的颜色可以共用。

**试排**　选中范围用轮廓，可拖动位置用实心点。去色后再辨认一次。

[Blackmagic Design](https://www.blackmagicdesign.com/products/davinciresolve/edit/) · [查看原图](https://images.blackmagicdesign.com/images/products/davinciresolve/edit/curve/curve-sm@2x.jpg?_v=1642655375)

## 07　限定器 · HSL　三条滑杆为什么不同色？

上面一条走完整个色相，中间一条逐渐变蓝，最下面是黑到白。三条范围的端点都由小手柄界定。色带直接预告了参数改变的方向。

**试排**　颜色工具可以用渐变解释变量。字号、间距等参数换成大小示例更直接。

[Blackmagic Design](https://www.blackmagicdesign.com/products/davinciresolve/color) · [查看原图](https://images.blackmagicdesign.com/images/products/davinciresolve/color/correction/ui-screen/ui-screen-xl.jpg?_v=1649312907)

## 08　曲线 · 对照　网格该有多亮？

官网把相似的两幅人像并置，曲线面板从下方压入。面板里能同时看到网格、分布和斜线，最细的网格退在后面，彩色通道仍能分开。

**试排**　先只画数据，再把标尺加到刚好能定位的位置，检查曲线是否仍清楚。

[Blackmagic Design](https://www.blackmagicdesign.com/products/davinciresolve/color) · [查看原图](https://images.blackmagicdesign.com/images/products/davinciresolve/color/autocontrast/custom-curves.jpg?_v=1774414343)

## 09　剪辑页 · 拖入示意　何时才需要一列动作？

图里缩小的画面横跨两个预览，右边列出多个带图标的去向。文字就靠在目标区域的外侧。箭头是官网对操作方向的说明，静帧无法确定出现时长。

**试排**　在选片工具里只在拖动时提示目标区，取消拖动后检查提示是否消失。

[Blackmagic Design](https://www.blackmagicdesign.com/products/davinciresolve/edit/) · [查看原图](https://images.blackmagicdesign.com/images/products/davinciresolve/edit/timeline/timeline-xl.jpg?_v=1649744606)

## 10　局部 · 模式条　一条红线够不够？

底部 Edit 图标所在位置有一块更暗的底，文字变亮，图标有颜色，底缘还压着一条很短的暖色线。三个提示都扎在当前这一格，没有扫过整条栏。

**试排**　把模式栏变为灰度，检查亮字和深底能否单独说明当前位置。

[Blackmagic Design](https://www.blackmagicdesign.com/products/davinciresolve) · [查看原图](https://images.blackmagicdesign.com/images/products/davinciresolve/overview/onesolution/carousel/edit@2x.jpg?_v=1776043038) · 局部范围 30% / 94% / 40% / 6%

## 11　局部 · 右侧检查器　怎样让小字成列？

右侧一组短标签从相近位置起排，滑杆共用轨道宽度，参数值又在右方形成一列。细小的菱形落在数字外边。沿一列上下读，不必反复横穿整行。

**试排**　把一组参数改成不同位数，检查小数点、单位和按钮能否保持稳定。

[Blackmagic Design](https://www.blackmagicdesign.com/products/davinciresolve) · [查看原图](https://images.blackmagicdesign.com/images/products/davinciresolve/overview/onesolution/carousel/edit@2x.jpg?_v=1776043038) · 局部范围 83% / 3% / 17% / 43%

## 12　局部 · 节点关系　缩小后还剩什么？

节点里有很小的照片，卡片之间则有清晰的线和端点。即使看不清每张图的内容，几排节点间的转向仍然可读。远看关系，近看内容。

**试排**　把项目版本关系图缩到四分之一，检查分支和汇合点有没有混在一起。

[Blackmagic Design](https://www.blackmagicdesign.com/products/davinciresolve) · [查看原图](https://images.blackmagicdesign.com/images/products/davinciresolve/overview/onesolution/carousel/color@2x.jpg?_v=1776043036) · 局部范围 71% / 6% / 29% / 45%
