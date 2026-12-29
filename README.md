# Design Atlas

**English** · [简体中文](README.zh-CN.md)

Design Atlas is a system for studying design, making creative decisions with AI, and developing personal taste. It starts with what a person should notice, feel, or do. The designer can challenge an idea, the person commissioning the work can reject any direction, and each decision keeps the context that made it useful.

**Try one question.** What should a passerby recognize from across the street? Look at the first three [Swiss concert posters](docs/swiss-style.md). One makes rhythm visible with circles. Another turns a program into a block of type. Which idea survives when the poster becomes a phone-sized invitation? [Follow the example](examples/listening-room/README.md) from the first brief to a decision that a later project might reverse.

## Windows reader 0.7.0

[Build the reader](desktop/Reader/README.md) for Windows x64 to read research, browse the Design Atlas section of Eagle and try the examples. Use the conversation for review. An existing workspace remains separate.

With no library, start with the [three exhibition layouts](examples/florilegium/README.md), [36 Bootstrap examples](examples/bootstrap/README.md), [13 design materials](examples/materials/README.md) or [ferry timetable](examples/crossing/README.md). Open the HTML files locally. Third-party terms are listed with each collection.

## Explore the system

| Start here | What you can do |
| --- | --- |
| [Design principles](DESIGN.md) · [Vision](docs/vision.md) | Clarify intent, decide when references help, and keep authorship and veto power with the user. |
| [Study index](docs/atlas.md) · [Daily research](docs/daily/) | Find work by design question. Distinguish a source, an observation, and a hypothesis worth trying. |
| [Swiss Style](docs/swiss-style.md) · [Memphis](docs/memphis.md) | Study 24 works through two different interactive exhibitions. Download the repository and open [swiss.html](swiss.html) or [memphis.html](memphis.html) locally. |
| [Project kit](kit/README.md) · [Worked example](examples/listening-room/README.md) | Start a brief, explain a draft's tradeoffs, and record exactly what was accepted or rejected. |
| [Aesthetic memory](kit/aesthetic-memory.md) · [Counterexamples](kit/counterexamples.md) | Keep a judgment tied to its context. Include an exception and decide what, if anything, to reuse in a later brief. |
| [Research and Eagle](docs/daily.md) · [Topic format](docs/topics.md) | Trace published studies to their sources and keep private study images separate. |
| [Windows workspace](desktop/README.md) · [Codex reviews](desktop/review.py) | Compare references on a canvas, inspect rationale, mark a detail, and request another draft from its original conversation. |

## Get started

**For the complete system**, [download the repository](https://github.com/castlale/DesignAtlas/archive/refs/heads/main.zip) or clone it. Start with the [system guide](docs/system.md). You can read the studies and use the Markdown kit without installing software. Research, templates and the app interface are primarily in Chinese.

**For the legacy Windows workspace**, [build 0.4.0 from source](desktop/README.md#构建和测试). Continue in chat by default. Use Atlas for comparison or annotation, with one decision per version and scope. The [PowerPoint adapter](integrations/ppt-master/README.md) is optional.

**For the earlier packaged app**, download [v0.3.6 for Windows x64](https://github.com/castlale/DesignAtlas/releases/tag/v0.3.6), install the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0), extract the entire ZIP, and run ~DesignAtlas.exe~. It starts with an empty workspace. See the [build and integration guide](desktop/README.md).

## What belongs to you

The public repository contains the method, research, experiments, reusable files, and software. Your project files, private feedback, preferences, Eagle library, and conversation bindings stay local. No scheduled jobs or account connections are installed by cloning the repository. Linked artwork belongs to its respective rights holders.

[Project decisions](docs/decisions.md) · [Roadmap](docs/roadmap.md) · [Desktop architecture](docs/desktop-architecture.md) · [Interaction design](docs/interaction-architecture.md)
