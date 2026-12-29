# 花期之外 · 同一场展览的三种看法

[打开图录](index.html#folio)　[看招贴](index.html#poster)　[查场次](index.html#agenda)

用浏览器直接打开 `index.html`。展览、场次和余位都是虚构的。无需网络、注册或付款。作品和馆藏编号来自克利夫兰艺术博物馆。三种版式共用一个页面，可以边选边换。刷新页面会清空模拟预约。

## 试着带两位朋友来看展

- **周六下午看哪一场？** 先选 15:30，把人数调到 3 人。只剩两位，这一场应取消选中。周六 13:30 还有四位，在二楼版画厅集合。
- **周日 13:20 才到呢？** 13:30 已满，选 15:30，核对 16:15 结束。切换版式后检查日期、时间、人数和正在看的图版。按 Esc 回到「核对预约」。确认模拟预约后可重新选择。
- **图上还有什么？** 在招贴上看第一幅百合，打开「查看全幅」找鳞茎和根须。左右方向键能换画。第二幅的长叶和黄花、第三幅的两枝花序应各有自己的介绍。关闭后继续看原来打开的图版。

图录保留完整纸边，招贴用大字和局部图像招呼经过的人，场次表让人比较两天的六场导览。三个入口有相同的可选项。图录与招贴先选日，场次表直接把日期放到场次上方。

## 取用和改动

[数据](programme.json)提供图版、场次和导览时长。[版面](layouts.css)决定阅读顺序和取景。[交互](visit.js)共用选择、清空、确认和键盘路径。[页面](page.html)与[构建脚本](build.py)负责内嵌资源。本例限定 2027 年 4 月 17 至 18 日，每天三场，1 至 3 人。换展期、场数或标题时须同步检查文案、字形覆盖、日期和边界测试。

- 单选、下拉框、按钮组和对话框取自[本地 Bootstrap 系列](../bootstrap/README.md)。采用 Bootstrap 5.3.9 与 Popper 2.11.8 的 MIT 许可版本。
- [设计材料](../materials/README.md)提供 Lucide 图标、Space Grotesk 数字、Noto Serif SC 与 Noto Sans SC 的改名试验字集。正文依赖本机中文字体。许可和图版出处在页面底部，源文件与上游资料的对应关系见[材料清单](../materials/sources.json)。
- 三张 CC0 图版为 [2020.164](https://www.clevelandart.org/art/2020.164)、[1955.322](https://www.clevelandart.org/art/1955.322)、[1955.326](https://www.clevelandart.org/art/1955.326)。保留网页尺寸原始 JPEG。招贴通过 CSS 取景。查看全幅使用同一文件。见[馆方开放政策](https://www.clevelandart.org/open-access)。

## 复验

从仓库根目录运行。构建只需 Python 3.12 或更高版本与两套本地示例。浏览器检查还需 Python Playwright、Pillow 及本机 Edge 或 Chrome。每次指定未使用的证据目录。页面自动化离线运行。`--check` 只核对构建结果，改稿后去掉该参数重新生成。

```powershell
python -B -X utf8 examples/florilegium/build.py --check
python -B -X utf8 examples/florilegium/tests/shots.py .local/qa/floral-layout msedge examples/florilegium
python -B -X utf8 examples/florilegium/tests/verify.py .local/qa/floral-task msedge examples/florilegium
python -B -X utf8 examples/florilegium/tests/transfer.py .local/qa/floral-transfer chrome
```

核对预约仅是演示，不能据此判断真实库存、并发扣位、网络失败或真实访客偏好。
