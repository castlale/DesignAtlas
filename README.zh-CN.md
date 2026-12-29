# Design Atlas · 设计图谱

[English](README.md) · **简体中文**

Design Atlas 是一套让人与 AI 一起研究设计、做出选择、积累审美判断的系统。它关心一件作品为什么打动人，也关心同一种手法到了下个项目，什么时候应该放弃。

**先试一个问题。** 隔着一条街，你希望路人先认出什么？看[瑞士专题](docs/swiss-style.md)开头的三张音乐会海报。一张用圆提示节奏，一张把节目单排成一整块，另一张把半张纸留给系列名。换成手机里的一张邀请函，你还会选同一张吗？

[从一场虚构的听音会走完整个流程](examples/listening-room/README.md) · [按设计问题找作品](docs/atlas.md) · [拿一份空白项目模板](kit/README.md)

## Windows 阅读版 0.7.0

[从源码构建阅读版](desktop/Reader/README.md)，在同一扇窗口读专题和研究、浏览 Eagle 素材、试用案例。设计评审留在会话。旧工作台与数据分开保留。

没有本机资料也可以试用[三种展览版式](examples/florilegium/README.md)、[36 个 Bootstrap 组件和用法](examples/bootstrap/README.md)、[13 个设计材料样本](examples/materials/README.md)和[轮渡班次](examples/crossing/README.md)。下载后直接打开各例的 HTML 即可。第三方许可随各自的示例保留。

## 怎么用这套系统

| 当你想…… | 从这里开始 |
| --- | --- |
| 和 AI 说清楚这次要表达什么 | [设计总纲](DESIGN.md) · [最初的构想](docs/vision.md) |
| 学习作品，知道具体能借哪一处 | [作品索引](docs/atlas.md) · [每日研究](docs/daily/) · [公众怎样看“AI 味”](docs/ai-aesthetics.md) |
| 亲手改变一处构图或物件细节，再恢复原样 | 001 [瑞士国际主义](docs/swiss-style.md) · 002 [孟菲斯](docs/memphis.md)，各有 12 件作品 |
| 看稿时知道每版为什么这样做 | [设计依据示例](examples/listening-room/notes.json) · [选稿与回稿](desktop/README.md#在软件里选稿) |
| 说清自己认可的是哪一处，下次是否还要用 | [项目复盘](kit/project-review.md) · [审美记忆](kit/aesthetic-memory.md) · [反例库](kit/counterexamples.md) |
| 了解研究如何进入资料库和工作台 | [系统分工](docs/system.md) · [日稿与 Eagle](docs/daily.md) · [专题接入](docs/topics.md) |

## 两种获取方式

**完整系统**　[下载仓库](https://github.com/castlale/DesignAtlas/archive/refs/heads/main.zip)，解压后从 [DESIGN.md](DESIGN.md) 或[项目工具包](kit/README.md)开始。双击 [swiss.html](swiss.html) 翻阅海报，或在 [memphis.html](memphis.html) 里拿走 Super 的轮子、转动 Tahiti 的灯头。GitHub 代码预览不运行交互，查看外部原图需要联网。

**旧工作台 0.4.0**　[从源码构建](desktop/README.md#构建和测试)。默认在聊天连续修改，需要并排比较、局部批注或集中看稿时再用[选稿](desktop/README.md#在软件里选稿)。[PPT 适配器](integrations/ppt-master/README.md)支持整份定稿和页内定位。

**历史安装包**　[下载 Windows x64 版 0.3.6](https://github.com/castlale/DesignAtlas/releases/tag/v0.3.6)，安装 [.NET 10 桌面运行时](https://dotnet.microsoft.com/download/dotnet/10.0)，完整解压并运行 ~DesignAtlas.exe~。首次为空白画布，可自行导入图片。配置本机资料后再使用图谱、复盘、审美和选稿。详见[运行与构建](desktop/README.md)。

## 公开到哪里为止

仓库共享研究方法、案例文字、原始出处、交互实验、模板与程序源码。你的原图、反馈原话、私人审美记录、画布、对话绑定和 Eagle 库由你保管。克隆项目不会自动连接账号或创建定时任务。第三方作品权利归原权利人。

[项目决策](docs/decisions.md) · [阶段与实测](docs/roadmap.md) · [桌面架构](docs/desktop-architecture.md) · [交互架构](docs/interaction-architecture.md)
