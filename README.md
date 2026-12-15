# Design Atlas

**English** · [简体中文](README.zh-CN.md)

A Windows workspace for studying visual design and reviewing drafts. Compare references on an infinite canvas, mark what should stay or change, and see the reasoning behind each proposal.

## Start using Design Atlas

1. Download the [Windows x64 release](https://github.com/castlale/DesignAtlas/releases/tag/v0.3.6) and install the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).
2. Extract the entire ZIP into a writable folder. Keep the libraries and runtimes folder beside DesignAtlas.exe.
3. Run DesignAtlas.exe and add your own images to the blank canvas. The interface and research notes are in Chinese.

The app stores your workspace locally. The download contains no private references, review history, Eagle library, or Codex credentials. To read the studies without the desktop app, download the repository and open [Swiss Style](swiss.html) or [Memphis](memphis.html) in a browser. Original images load from the credited sites.

## What's in 0.3.6

- Read each draft's rationale and tradeoffs next to the preview. Open a reference to compare it with the draft.
- Mark details to keep or revise. With a configured local Codex installation, you can send confirmed feedback to the originating conversation.
- Browse verified local research notes and illustrations, check Eagle sync status, and bring examples onto the canvas. The app does not download the repository or populate your library automatically.

## Build and documentation

Use the .NET 10 SDK on Windows. From the repository root, run

~~~powershell
dotnet publish desktop/DesignAtlas.csproj -c Release --self-contained false -o .local/DesignAtlas-P2-0.3.6
~~~

The [desktop guide](desktop/README.md) covers optional Python and Codex integration, data locations and tests. See the [design principles](DESIGN.md), [roadmap](docs/roadmap.md), [daily studies](docs/daily) and [topic format](docs/topics.md) for the research workflow. Third-party artwork belongs to its respective rights holders.
