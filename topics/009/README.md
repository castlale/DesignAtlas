# 009 · Lucide 线性图标｜箭头没转，动作怎么反了？

想象你在给一款协作软件做工具栏。最右边是退出登录，下一屏相同位置又出现一支朝右的箭。这次它让人登录。先把两支箭旁的门框遮住，再把门框放回来。变的是谁在门里，谁在门外。

[打开离线对照页](index.html) · [直接比较登录](index.html#plate-11) · [中文试排](index.html#lab)

## 读图方法

锁定 [Lucide 0.468.0](https://github.com/lucide-icons/lucide/releases/tag/0.468.0) 的十二个 SVG。[发行记录](https://registry.npmjs.org/lucide) 中该版本发布于 2024 年 12 月 5 日。年份指样本版本，个人署名按各件元数据列出贡献者账号，不能当作独立作者或首创年份。

坐标以左上角为原点，向右、向下为正。每张画布为 24 × 24，笔画宽 2，端点和连接处均为圆形。下文长度按路径中心线计，净空另行说明。参阅 [Lucide 设计原则](https://lucide.dev/contribute/icons/design-principles)。尺寸和坐标取自这一版原件，阅读顺序及中文建议来自本次观察。图标的含义仍需放回具体界面确认。

观察时先看按钮里的小图，再看放大图。页面提供 16、24、32 三档 CSS 像素的同一图形。放大图上的辅助网格、蓝色与文字属于本次研读排版。

## 加号安在哪里

### 01　把加号收进纸里

新建文件 · [file-plus](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/file-plus.svg) · [贡献记录](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/file-plus.json) · [原始 SVG](https://raw.githubusercontent.com/lucide-icons/lucide/0.468.0/icons/file-plus.svg)

colebemis、ericfennis、danielbayley

文件外框闭合，右上角折回一小块。加号中心在 (12,15)，比画布中心低三格。它和折角没有挤到一起。

沿竖线往上量，加号顶端的中心线在 y=12，折角横线在 y=8。两笔各有一格半径，纵向还留两格净空。这个空当给了下半页一块单独的书写区。

**中文试排**　给「新建稿件」配图时保留折角。若加号上移，先看它是否与折角粘连。

### 02　纸边为加号让路

新建文件 · 开边 · [file-plus-2](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/file-plus-2.svg) · [贡献记录](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/file-plus-2.json) · [原始 SVG](https://raw.githubusercontent.com/lucide-icons/lucide/0.468.0/icons/file-plus-2.svg)

ericfennis、karsa-mistmere、danielbayley

加号仍是两条六格长的线，中心从 (12,15) 移到 (6,15)。纸张左边在 y=8 收笔，下方只剩底边托住加号。

用手遮住左下角，剩下的上沿和右边仍能指向文件。与上一枚比较，变化包括加号位置和左边线的长度，不能把两枚的辨认差异只归给其中一项。

**中文试排**　在「添加附件」旁试开边版。若同时缺了折角，单看轮廓可能认不出纸张。

### 03　上沿一阶分出文件夹

新建文件夹 · [folder-plus](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/folder-plus.svg) · [贡献记录](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/folder-plus.json) · [原始 SVG](https://raw.githubusercontent.com/lucide-icons/lucide/0.468.0/icons/folder-plus.svg)

colebemis、csandman、ericfennis、karsa-mistmere

文件夹比前两枚更宽。上沿从左边的短平台向下接到长平台，加号中心升到 (12,13)。底边仍是一整笔。

先遮住两枚加号，看看哪条边能区分容器和纸张。两边的留白给了横向展开的空间，真正区分物件的细节却只占上沿一小段。

**中文试排**　把「新建文件夹」和「新建文件」并排。若缩小后看不清上沿，别把两个按钮都写成「新建」。

### 04　人头像左挪了三格

添加成员 · [user-plus](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/user-plus.svg) · [贡献记录](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/user-plus.json) · [原始 SVG](https://raw.githubusercontent.com/lucide-icons/lucide/0.468.0/icons/user-plus.svg)

colebemis、csandman、ericfennis、karsa-mistmere

圆心在 (9,7)，肩线也绕 x=9 展开。加号独占右侧，横线从 x=16 到 22。它没有落进头像圆里。

头和肩原本就要分开，再把加号放到两者之间，会多出第三种解释。挪动整个人形，让右边只用来读动作。发送邀请和直接入组还要靠文字区分。

**中文试排**　成员列表用「邀请成员」。若加号贴住肩头，先移开头像，再考虑缩小加号。

## 斜线经过时，谁让路

### 05　留下铃舌那一小弯

通知静音 · [bell-off](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/bell-off.svg) · [贡献记录](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/bell-off.json) · [原始 SVG](https://raw.githubusercontent.com/lucide-icons/lucide/0.468.0/icons/bell-off.svg)

colebemis、csandman、mittalyashu、ericfennis、danielbayley

斜线从 (2,2) 到 (22,22)，碰到铃沿右端。下方有一段独立小弧，右侧铃身在抵达斜线前已停笔。

遮住小弧再看，钟罩也可能像一顶帽子。线条最短的部分有时最能说明物件。斜线给出否定意味，不能单靠它区分永久关闭和临时暂停。

**中文试排**　「暂停通知」先保住底部弧线。若它在小尺寸消失，补文字说明暂停到何时。

### 06　眼睛只剩半个内圈

隐藏内容 · [eye-off](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/eye-off.svg) · [贡献记录](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/eye-off.json) · [原始 SVG](https://raw.githubusercontent.com/lucide-icons/lucide/0.468.0/icons/eye-off.svg)

colebemis、csandman、ericfennis、karsa-mistmere

外眼形在左上、右下各有断口，内圈只留斜线左下的一段弧。两端的眼角依然能对上。

把斜线想象成一片遮挡，圆弧仍能补成瞳孔。最容易误判的地方在交互层面，带斜杠的眼睛既可能表示现在不可见，也可能表示按下将隐藏。

**中文试排**　密码框直接写「显示密码」或「隐藏密码」。若图标描述现状，读屏名却要说清按下的动作。

### 07　底座撑住了两层弧

麦克风静音 · [mic-off](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/mic-off.svg) · [贡献记录](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/mic-off.json) · [原始 SVG](https://raw.githubusercontent.com/lucide-icons/lucide/0.468.0/icons/mic-off.svg)

colebemis、csandman、ericfennis、karsa-mistmere

麦克风内侧胶囊和外侧托架都在斜线附近断开。下方一根短竖线从 y=19 延伸到 22，仍接在托架中央。

先从底部竖线往上读，再看右侧悬着的一小截弧。前者托住物体，后者让人知道外面还有一层。缩图检查时，两层之间的缝比顶端圆弧是否完美更值得盯住。

**中文试排**　会议工具栏试排「解除静音」。若只写「关闭」，用户可能误以为要离开会议。

### 08　最短的一笔是圆点

无线连接断开 · [wifi-off](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/wifi-off.svg) · [贡献记录](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/wifi-off.json) · [原始 SVG](https://raw.githubusercontent.com/lucide-icons/lucide/0.468.0/icons/wifi-off.svg)

colebemis、ericfennis

最下端的路径横向只走了 0.01 格。圆头让它看成一点。上方最短的完整弧保留下来，外面两层弧都拆成了左右两段。

把底部一点和紧邻的短弧看成一个小扇形。即使外两层已被打断，这个朝上展开的起点还在。断开连接、没有信号和手动关闭需要分别写明。

**中文试排**　在「无线网络已关闭」旁连同圆点一起缩图。若只见斜杠，不要用它解释断网原因。

## 先找边界，再读箭头

### 09　箭尖没有碰到托盘

下载 · [download](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/download.svg) · [贡献记录](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/download.json) · [原始 SVG](https://raw.githubusercontent.com/lucide-icons/lucide/0.468.0/icons/download.svg)

colebemis、csandman、ericfennis

托盘两端升到 y=15，箭尖也停在 y=15。尖端和底边中心线还相距六格，正落在开口的中央。

横着看，两个端点和箭尖在一条线上。竖着看，仍有一截空白可以让箭继续落下。开口给箭指定了落点，文案再告诉人下载哪个版本。

**中文试排**　「下载原图」保留托盘。若单独只剩向下箭头，放在长页面里容易被读成向下滚动。

### 10　托盘不翻，箭头翻

上传 · [upload](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/upload.svg) · [贡献记录](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/upload.json) · [原始 SVG](https://raw.githubusercontent.com/lucide-icons/lucide/0.468.0/icons/upload.svg)

colebemis、csandman、ericfennis

托盘与上一枚使用相同路径，竖杆仍在 x=12，箭尖却从 y=15 换到 y=3。箭尾从开口中央离开。

这两枚最适合叠在一起看。两条斜边换了位置，容器和竖杆完全重合。让变化集中在箭尖，工具栏里就能同时保留共同任务和相反方向。

**中文试排**　在「上传照片」和「下载原图」间切换时保持托盘稳定。若整枚旋转，托盘也会翻到上方。

### 11　右边框接住箭尖

登录 · [log-in](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/log-in.svg) · [贡献记录](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/log-in.json) · [原始 SVG](https://raw.githubusercontent.com/lucide-icons/lucide/0.468.0/icons/log-in.svg)

colebemis、csandman、ericfennis

右边的框向左开口。箭身从 x=3 指向 x=15，终点与开口上下端对齐，离右侧竖边还有六格。

沿着箭身从左往右走，先经过大片空地，再遇到围住终点的边。遮住框，箭头只说明向右。这里的进入感来自终点和边界的关系。

**中文试排**　给「登录账号」保留右边框。若只放箭头，旁边又有「下一步」，两个动作会难分。

### 12　换到左边的是门框

退出登录 · [log-out](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/log-out.svg) · [贡献记录](https://github.com/lucide-icons/lucide/blob/0.468.0/icons/log-out.json) · [原始 SVG](https://raw.githubusercontent.com/lucide-icons/lucide/0.468.0/icons/log-out.svg)

colebemis、csandman、ericfennis

箭仍向右，箭身从 x=9 走到 21。框退到左边，开口朝右，两个端点改与箭尾对齐。

对照上一枚，两支箭的水平长度都是十二格，右移了六格。框从接住箭尖变成送出箭尾。只看箭头方向无法决定这个按钮会让谁离开什么。

**中文试排**　账号菜单写全「退出登录」。若旁边还有「离开工作区」，给后者另配动作说明。

## 中文实验 · 加入片单

画一个带播放三角的框，把加号安在右下角。左稿把加号中心固定在 x=19，右稿只改变加号的横坐标。先移到 12，再移到 16 和 21，最后按「复原」。画布宽 24 格，右框中心线位于 x=16，其他线条与按钮文字保持原位。这是一张原创试排，没有改动上面的十二个源文件。

先看小图，问自己哪一处还能认出完整加号，再看放大图找重合的笔画。加号的竖笔落到框线上时，线条会合并。即便移开，横笔也可能挨到边框。尝试用「新建片单」和「加入片单」分别解释同一幅图，判断哪些差异需要文字说清。这个实验只演示几何位置，未对真实用户做识别率测试。

## 图形来源与许可

核对于 2026-12-22。交互页内嵌这十二件开源矢量原件的路径，统一按当前文字色呈现，不调用外部脚本。依据[此版本许可](https://github.com/lucide-icons/lucide/blob/0.468.0/LICENSE)保留声明，并附[项目现列 Feather 许可](https://github.com/lucide-icons/lucide/blob/main/LICENSE)。声明适用于相应图标。

```text
ISC License

Copyright (c) for portions of Lucide are held by Cole Bemis 2013-2022 as part of Feather (MIT). All other copyright (c) for Lucide are held by Lucide Contributors 2022.

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above
copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.

Feather portions in download, upload, log-in, log-out

The MIT License (MIT)

Copyright (c) 2013-present Cole Bemis

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
