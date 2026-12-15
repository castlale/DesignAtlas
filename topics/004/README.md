# 004 · ARC Raiders

半透明轮盘、奶油白说明页和一枚黄色按钮。画面很满时，菜单怎样挤出一块能读的地方？

[交互实验 · 轮盘半径](index.html) · [作品索引](index.json) · [设计图谱](../../docs/atlas.md)

下载单文件 HTML 后用浏览器打开。原创中文实验可离线操作。第三方界面保留出处和原图链接，点击才会联网。局部页和全图共用原图，位置按距左、距顶、宽、高的百分比标注。

## 背景退几步，动作往前站

先看标记轮盘。圆心对着风景，八个符号围在外圈，中间留给取消。再看地图和制作菜单，它们要求人停下来读，所以画面从一个圆变成有明确方向的栏。控件形状随着要读的信息量改变。

轮盘只占视野中央，背景仍可见。设置页把背景压暗、模糊，让一行行白字有稳定的明暗关系。制作页把长说明放进一整块暖白，动作再压到这块纸的底边。轮廓、明度和位置在同时分工。

## 取色记录

制作页原图 3840 × 2160。左侧深底 #0B0D1A（260,688），说明底 #FAEEE0（3100,1100），下方动作黄 #FFBC13（3020,1750）。浅底上的黄和深底上的黄反差不同，动作文字依然需要深色。

## 放进自己的项目

给照片审阅器做一组短命令，缩小轮盘半径，观察文字从何时开始相撞。再试着把“比较”改成“添加到对照组”。半径继续放大就会盖住主体，遇到长句应该换成列表。离线试排可以直接切换短名和长名。

## 边界

触屏上的手指会挡住中心，键盘用户也需要线性入口。静态画面没有提供操作时间、触发距离或可用性数据。制作、地图、日志、设置图来自社区归档，具体平台和版本可能不同。

## 图像与测量说明
Embark Studios 游戏界面。图像来自 ARC Raiders Wiki 的 Game UI 社区归档。查阅于 2026-12-14。色值按原图左上角为零点，取压缩图中指定像素，限于这幅画面。文中的解释和试排是研读判断，未经过用户测试。

## 01　标记轮盘 · Ping　圆心为什么要空着？

图标贴着外圈排开，中心只留一个很小的取消提示。半透明暗圆压住天空和草地，人物轮廓还能穿过菜单。圆心是视线回来的地方。

**试排**　调小半径，让八个中文短词挨近，找到开始互相干扰的位置。

[Embark · ARC Raiders Wiki](https://arcraiders.wiki/wiki/Game_UI) · [查看原图](https://arcraiders.wiki/w/images/d/de/Ping_wheel.jpg)

## 02　表情轮盘 · Emote　动作要占多少面积？

手掌、笑脸和全身姿势共享一圈。全身图形细长，手势是紧凑的白块。外框一样大时，露出来的白色面积仍决定了哪些图标更重。

**试排**　给一套工具图标做黑白剪影，比较实际墨量，再调尺寸。

[Embark · ARC Raiders Wiki](https://arcraiders.wiki/wiki/Game_UI) · [查看原图](https://arcraiders.wiki/w/images/7/7f/Emoji_wheel.jpg)

## 03　快捷轮盘 · Quick use　两圈信息如何错开？

外圈放物品图像，数字小签往里面收。图像说明是什么，短签提供另一个识别线索。空出的左半圈让这一组看起来明显偏右。

**试排**　把快捷键收在内圈，检验数字与对应图标能否沿同一条半径找到。

[Embark · ARC Raiders Wiki](https://arcraiders.wiki/wiki/Game_UI) · [查看原图](https://arcraiders.wiki/w/images/a/ab/Quick_use_wheel.jpg)

## 04　制作页 · Crafting　一件物品的三个尺度

左边小格展示选项，中间把当前物品单独放大，右侧暖白纸面排进说明。三个区域共用同一件东西，视线由选择移到核对，再落到操作。

**试排**　做作品模板选择器时先放大示例，让参数只占右边一栏。

[Embark · ARC Raiders Wiki](https://arcraiders.wiki/wiki/Game_UI) · [查看原图](https://arcraiders.wiki/w/images/c/c4/Crafting_%28default%29.jpg)

## 05　地图页 · Map　哪里能盖住地图？

任务从左边伸进来，右上角图例叠在地图上，两侧都压了深色。中间留给路线和标记，底部按键提示另起一排。图形的密度决定遮罩应该下多重。

**试排**　给校园摄影地图加说明层，先检查人最想看的位置有没有被卡片挡住。

[Embark · ARC Raiders Wiki](https://arcraiders.wiki/wiki/Game_UI) · [查看原图](https://arcraiders.wiki/w/images/4/44/In-game_map.jpg)

## 06　日志页 · Logbook　两列为什么不等高？

左侧 DAILY 和右侧 TRIALS 从同一高度开始，条目数却不同。每条里重复出现细进度条，读者可以按相同的行距往下找，短列自然结束。

**试排**　把本期和往期选稿分两列，让短列在最后一件自然收尾。

[Embark · ARC Raiders Wiki](https://arcraiders.wiki/wiki/Game_UI) · [查看原图](https://arcraiders.wiki/w/images/4/4c/Logbook.jpg)

## 07　设置页 · General　解释跟焦点一起走

左边一行一项，值靠右。最上方的当前行有一圈较亮的描边。右上角暖白块重复了该行名字，解释只占一处，不必在每行下面再排一段。

**试排**　把导出选项的长说明集中到右侧，重复选项名以防看错。

[Embark · ARC Raiders Wiki](https://arcraiders.wiki/wiki/Game_UI) · [查看原图](https://arcraiders.wiki/w/images/0/04/Settings.jpg)

## 08　物品页 · Inventory　空格也在说明容量

连续的小方格里，有些只剩轮廓，有些左下角带颜色。大格和小格放在同一排标题下。空格传达还有多少位置，组与组之间却干脆断开。

**试排**　给一张限定九幅的组照留下空槽。自由图库就别画多余的框。

[Embark · ARC Raiders Wiki](https://arcraiders.wiki/wiki/Game_UI) · [查看原图](https://arcraiders.wiki/w/images/e/e3/Inventory_%28default%29.jpg)

## 09　局部 · 动作区　黄只占最后一行

右边说明块的大部分面积留给名称、数值和空隙。黄色被收进底边的一枚长圆按钮，文字和按键符号都用深色。靠近它的材料信息仍在浅底上。

**试排**　把“应用模板”留在摘要底边，把“查看说明”退回普通文字。

[Embark · ARC Raiders Wiki](https://arcraiders.wiki/wiki/Game_UI) · [查看原图](https://arcraiders.wiki/w/images/c/c4/Crafting_%28default%29.jpg) · 局部范围 69% / 10% / 28% / 80%

## 10　局部 · 选项矩阵　一块浅底如何指向详情？

放大左边的矩阵。多数格子压暗，只在角落留小色块。当前格整块变浅，和远处的说明页同色。拿掉连线仍能猜出哪个项目正被讲解。

**试排**　在缩略图上同时试角标和整格反白，分别表示分类和当前选择。

[Embark · ARC Raiders Wiki](https://arcraiders.wiki/wiki/Game_UI) · [查看原图](https://arcraiders.wiki/w/images/c/c4/Crafting_%28default%29.jpg) · 局部范围 4% / 11% / 27% / 63%

## 11　局部 · 设置行　左右两端各管一件事

名称从同一条左边线出发，值和方向符号向右靠。组名下的一小段空隙切开长清单。只扫右边也能比较哪些行是开或关。

**试排**　用三种长度的中文选项名检查右侧数值是否仍排成一列。

[Embark · ARC Raiders Wiki](https://arcraiders.wiki/wiki/Game_UI) · [查看原图](https://arcraiders.wiki/w/images/0/04/Settings.jpg) · 局部范围 4% / 9% / 47% / 59%

## 12　局部 · 进度条　颜色相同，长度不同

右列每张深底条目里都有窄横条，下方还留了数值。横条可以比较完成了多少，文字用于核对具体数量。两种信息的精度不一样。

**试排**　试给归档任务同时展示进度和剩余张数，完成后保留明确的完成字样。

[Embark · ARC Raiders Wiki](https://arcraiders.wiki/wiki/Game_UI) · [查看原图](https://arcraiders.wiki/w/images/4/4c/Logbook.jpg) · 局部范围 49% / 11% / 29% / 66%
