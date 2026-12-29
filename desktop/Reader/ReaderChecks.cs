#if DEBUG
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace DesignAtlas;

internal partial class ReaderWindow
{
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint WindowMessage(nint target, uint message, nint wParam, nint lParam);

    private nint Hit(FrameworkElement control, double? x = null, double? y = null)
    {
        var point = control.PointToScreen(new Point(x ?? control.ActualWidth / 2, y ?? control.ActualHeight / 2));
        // Ask this hidden test window which action Windows would dispatch. Never move the mouse.
        return WindowMessage(new WindowInteropHelper(this).Handle, 0x0084, 0,
            ((int)point.X & 0xffff) | ((int)point.Y << 16));
    }

    private string LogicalFocus()
    {
        if (FocusManager.GetFocusedElement(this) is not FrameworkElement target) return "none";
        return target.GetType().Name + " " + AutomationProperties.GetName(target);
    }

    private static int Check(Application app, string path, bool live)
    {
        string output = Path.GetFullPath(path);
        if (Directory.Exists(output) || !Path.GetFileName(output).StartsWith("reader-test-")) return 2;
        Directory.CreateDirectory(output);
        string log = Path.Combine(output, "checks.log");
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        app.DispatcherUnhandledException += (_, e) =>
        {
            File.AppendAllText(log, "ERROR " + e.Exception + "\n");
            e.Handled = true;
            app.Shutdown(3);
        };
        try
        {
            var fixture = Path.Combine(output, "fixture");
            var root = live ? ReaderIndex.ResearchRoot(AppContext.BaseDirectory) : Path.Combine(output, "empty");
            if (!live) EagleLibraryChecks.CreateFixture(fixture);
            var window = new ReaderWindow(root, Path.Combine(output, "profile"),
                live ? EagleLibrary.LoadAsync : token => EagleLibrary.LoadFixtureAsync(fixture, token))
            {
                ShowActivated = false, ShowInTaskbar = false, Opacity = 0,
                WindowStartupLocation = WindowStartupLocation.Manual, Left = 12, Top = 12,
                Width = 1296, Height = 856
            };
            bool ran = false;
            window.ContentRendered += async (_, _) =>
            {
                if (ran) return;
                ran = true;
                int code = 0;
                try { await window.Exercise(output, log, live); }
                catch (Exception e) { File.AppendAllText(log, "FAIL " + e + "\n"); code = 1; }
                finally { window.Close(); app.Shutdown(code); }
            };
            return app.Run(window);
        }
        catch (Exception e) { File.AppendAllText(log, e.ToString()); return 1; }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject node) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is T match) yield return match;
            foreach (var value in Descendants<T>(child)) yield return value;
        }
    }

    private static async Task Press(Button button)
    {
        var peer = new ButtonAutomationPeer(button);
        ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)!).Invoke();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }

    private async Task SendKey(Key key)
    {
        var input = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this),
            Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        RaiseEvent(input);
        if (!input.Handled) throw new InvalidDataException("Unhandled key " + key);
        await Settle();
    }

    private async Task OpenFocusedLink()
    {
        var link = (Button)FocusManager.GetFocusedElement(this);
        var input = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(this),
            Environment.TickCount, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent };
        link.RaiseEvent(input);
        if (!input.Handled) throw new InvalidDataException("Link did not handle the Enter key");
        await Settle();
    }

    private async Task Settle()
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var task = pending;
            await task.WaitAsync(TimeSpan.FromSeconds(26));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            UpdateLayout();
            if (!openingEagle && !refreshing && task == pending &&
                (example == null || example.Settled)) return;
            if (clock.Elapsed.TotalSeconds > 29)
                throw new TimeoutException($"Waiting for {shelf}: {Status.Text} / {Current().Id}");
            await Task.Delay(40);
        }
    }

    // The WPF visual tree omits native WebView2 pixels. Keep both the raw browser image
    // and a whole-frame view using the live host position. This is not a display capture.
    private async Task Snapshot(string output, string name)
    {
        await Settle();
        await Task.Delay(230);
        UpdateLayout();
        var wpf = new RenderTargetBitmap((int)Math.Ceiling(Frame.ActualWidth), (int)Math.Ceiling(Frame.ActualHeight),
            96, 96, PixelFormats.Pbgra32);
        wpf.Render(Frame);
        var browser = Descendants<WebView2>(Frame).FirstOrDefault(x => x.IsVisible);
        using var raw = new MemoryStream();
        if (browser?.CoreWebView2 is { } core)
        {
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, raw).WaitAsync(TimeSpan.FromSeconds(7));
            File.WriteAllBytes(Path.Combine(output, name + "-web.png"), raw.ToArray());
        }
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(wpf, new Rect(Frame.RenderSize));
            if (raw.Length > 0 && browser != null)
            {
                raw.Position = 0;
                var picture = BitmapFrame.Create(raw, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                dc.DrawImage(picture, new Rect(browser.TranslatePoint(default, Frame), browser.RenderSize));
            }
        }
        var combined = new RenderTargetBitmap(wpf.PixelWidth, wpf.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        combined.Render(visual);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(combined));
        using var file = File.Create(Path.Combine(output, name + ".png"));
        png.Save(file);
    }

    private static void AddPageFixtures(string output)
    {
        var fixture = Path.Combine(output, "fixture");
        EagleLibraryChecks.Add(fixture, "PAPER1", "青屿轮渡", "html", "Asset",
            Encoding.UTF8.GetBytes(ReaderIndex.Crossing.Document.ReplaceLineEndings("\r\n")));
        const string example = """
            <!doctype html><html lang="zh-CN"><meta charset="utf-8">
            <title>受限页面</title><style>
            body { margin: 4rem; background:#eee8df; color:#003f45; font: 24px sans-serif }
            @keyframes specimen { from{ transform:translateX(0) } to{ transform:translateX(45%) } }
            i { display:block; width:30%; height:6px; background:#b2482f; animation:specimen 1s linear infinite alternate }
            </style><p>仅供测试 · CSS 运动</p><i></i>
            <script>document.body.style.background='#000';document.querySelector('i').remove()</script>
            """;
        EagleLibraryChecks.Add(fixture, "HTML1", "排版与运动", "html", "Asset", Encoding.UTF8.GetBytes(example));
        EagleLibraryChecks.Add(fixture, "HTML2", "青屿轮渡", "html", "Asset",
            Encoding.UTF8.GetBytes(ReaderIndex.Crossing.Document + "\n"));
        string modal = ComponentSheet.All.Single(x => x.Key == "modal").Document;
        EagleLibraryChecks.Add(fixture, "KIT1", "Bootstrap 15 Modal", "html", "Asset",
            Encoding.UTF8.GetBytes(modal.ReplaceLineEndings("\r\n")));
        EagleLibraryChecks.Add(fixture, "KIT2", "Bootstrap 15 Modal", "html", "Asset",
            Encoding.UTF8.GetBytes(modal.Replace("qy-change-ticket", "qy-change-other")));
        string motion = MaterialSheet.All.Single(x => x.Id == "motion-animate").Document;
        EagleLibraryChecks.Add(fixture, "TRIAL1", "Motion", "html", "Asset", Encoding.UTF8.GetBytes(motion));
        EagleLibraryChecks.Add(fixture, "TRIAL2", "Motion", "html", "Asset", Encoding.UTF8.GetBytes(motion + " "));
        EagleLibraryChecks.Add(fixture, "HTML3", "长页", "html", "Asset", """
            <!doctype html><html><style>
              body{margin:0}section{height:100vh}#end{background:#205e49}
              a{display:block;width:100%;height:100vh}
            </style><section><a href="#end">页首</a></section><section id="end">页尾</section></html>
            """u8.ToArray());
    }

    // Measure the actual browser pixels without calling scripts in an untrusted frame.
    // The fixture script, if enabled, would remove the red mark and paint the background black.
    private static async Task<double> SamplePosition(CoreWebView2 view)
    {
        using var file = new MemoryStream();
        await view.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, file).WaitAsync(TimeSpan.FromSeconds(7));
        file.Position = 0;
        var source = BitmapFrame.Create(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var frame = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int width = frame.PixelWidth, height = frame.PixelHeight;
        byte[] pixels = new byte[width * height * 4];
        frame.CopyPixels(pixels, width * 4, 0);
        if (pixels[0] < 190 || pixels[1] < 190 || pixels[2] < 190) return -1;
        int count = 0;
        long sum = 0;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            if (pixels[i] < 90 && pixels[i + 1] < 103 && pixels[i + 2] > 143)
            { sum += i / 4 % width; count++; }
        }
        return count >= 100 ? (double)sum / count : 0;
    }

    private async Task CheckComponent(string output, Func<string, Button> action, Action<bool, string> require, string id)
    {
        Query.Text = "Bootstrap";
        Index.SelectedItem = Index.Items.Cast<ReadingEntry>().Single(x => x.Id == "eagle/" + id);
        await Snapshot(output, "bootstrap-first");
        require(example?.Browser?.Settings.IsScriptEnabled == true && showingEagleSample &&
            await example.Browser.ExecuteScriptAsync("!!document.querySelector('#qy-change-ticket')") == "true",
            "a recognized Eagle component opens directly on the live built-in example");
        await Press(action("资料与源码"));
        await Snapshot(output, "bootstrap-source");
        string code = ComponentSheet.All.Single(x => x.Key == "modal").Code;
        require(example == null && Descendants<TextBox>(Page).Any(x => x.IsReadOnly && x.Text.ReplaceLineEndings("\n") == code),
            "component source is the reusable fragment, with no hidden dependency bundle");
        await Press(action("试用内置组件"));
        await Settle();
        var core = example!.Browser!;
        require(core.Settings.IsScriptEnabled && !core.Settings.IsWebMessageEnabled &&
            !core.Settings.AreHostObjectsAllowed && await core.ExecuteScriptAsync(
                "document.documentElement.hasAttribute('data-single') && bootstrap.Modal.VERSION==='5.3.9' && !!document.querySelector('#qy-change-ticket')") == "true",
            "Eagle launches the matching built-in component only");
        await core.ExecuteScriptAsync("document.querySelector('#qy-change-ticket').click()");
        await Task.Delay(400);
        require(await core.ExecuteScriptAsync("document.querySelector('#qy-confirm').classList.contains('show')") == "true",
            "packaged modal opens");
        await Snapshot(output, "bootstrap-modal");
        await Press(action("返回 Eagle 源码"));
        await Settle();
        require(example == null && Current().Id == "eagle/" + id && Query.Text == "Bootstrap",
            "component returns to its own entry and filter");
        Query.Clear();
        await Settle();
    }

    private async Task CheckDocuments(string output, Action<bool, string> require, Func<string, Button> action)
    {
        string text = ReaderIndex.Crossing.Document;
        require(ReaderIndex.Counterpart("htm", text) == ReaderIndex.Crossing &&
            ReaderIndex.Counterpart("html", text + " ") == null && ReaderIndex.Counterpart("js", text) == null &&
            ReaderIndex.Counterpart("html", ReaderIndex.Notice.Document) == ReaderIndex.Notice,
            "only exact documents use the corresponding packaged study");
        async Task Open(string id)
        {
            Index.SelectedItem = Index.Items.Cast<ReadingEntry>().Single(x => x.Id == "eagle/" + id);
            await Settle();
            require(example == null && Descendants<TextBox>(Page).Any(box => box.IsReadOnly),
                "Eagle opens " + id + " as text by default");
        }
        Query.Text = "青屿轮渡";
        require(Index.Items.Count == 2, "two distinct files share a name");
        await Open("PAPER1");
        await Press(action("预览内置案例"));
        await Snapshot(output, "eagle-matched");
        require(example?.Browser?.Settings.IsScriptEnabled == true &&
            (await example.Browser.ExecuteScriptAsync("document.body.innerText")).Contains("16:40"),
            "only the built-in counterpart runs the interaction");
        await Press(action("返回 Eagle 源码"));
        require(example == null && Current().Id == "eagle/PAPER1" && Query.Text == "青屿轮渡",
            "return to the exact source, still filtered");
        await Open("HTML2");
        require(action("预览 HTML").IsEnabled, "same title and changed contents use restricted preview only");
        Query.Clear();
        await Open("KIT2");
        require(action("预览 HTML").IsEnabled && !Descendants<Button>(Page).Any(b =>
            b.Content?.ToString()?.Contains("试用内置组件") == true), "changed component cannot run as trusted");
        await Open("TRIAL2");
        require(action("预览 HTML").IsEnabled, "same name with one edited character has no script privileges");
        await CheckMaterialSource(output, action, require, "TRIAL1");
        await CheckComponent(output, action, require, "KIT1");
        await Open("HTML1");
        await Snapshot(output, "eagle-source");
        await Press(action("预览 HTML"));
        await Snapshot(output, "eagle-html");
        var core = example?.Browser ?? throw new InvalidDataException("missing isolated page");
        require(!core.Settings.IsScriptEnabled && !core.Settings.AreHostObjectsAllowed && !core.Settings.IsWebMessageEnabled &&
            await core.ExecuteScriptAsync("document.querySelector('iframe').getAttribute('sandbox') === ''") == "true",
            "no scripts, host bridge or frame privileges");
        var positions = new List<double>();
        for (int i = 0; i < 4; i++)
        {
            positions.Add(await SamplePosition(core));
            await Task.Delay(135);
        }
        File.WriteAllLines(Path.Combine(output, "motion-x.txt"), positions.Select(x => x.ToString("0.0")));
        require(positions.Min() > 0, "page script did not remove the mark or paint over the paper");
        require(positions.Max() - positions.Min() > 8, "CSS animation advances across four rendered frames");
        require(Back() && Current().Id == "eagle/HTML1" && example == null, "close animation without changing position");
        await Open("HTML3");
        await Press(action("预览 HTML"));
        await Settle();
        var browser = example!.Browser!;
        await Task.Delay(260);
        await browser.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
            """{"type":"mousePressed","x":100,"y":110,"button":"left","clickCount":1}""");
        await browser.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
            """{"type":"mouseReleased","x":100,"y":110,"button":"left","clickCount":1}""");
        await Task.Delay(260);
        require(await SamplePosition(browser) == 0, "link inside the restricted frame cannot receive a click");
        await browser.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",
            """{"type":"mouseWheel","x":100,"y":110,"deltaX":0,"deltaY":1800}""");
        await Task.Delay(480);
        require(await SamplePosition(browser) == -1, "wheel reaches the end of a long document with inactive links");
        Back();
        await Open("HTML1");
        // Insert a row ahead of the current item in the synthetic library.
        EagleLibraryChecks.Add(Path.Combine(output, "fixture"), "FIRST1", "000 新条目", "txt", "Asset", "新行"u8.ToArray());
        int prior = Index.SelectedIndex;
        await Press(Refresh);
        await Settle();
        require(Current().Id == "eagle/HTML1" && Index.SelectedIndex == prior + 1,
            "stable ID survives an inserted sibling");
        string metadata = Path.Combine(output, "fixture", "images", "HTML1.info", "metadata.json");
        var changed = JsonNode.Parse(File.ReadAllText(metadata))!.AsObject();
        changed["isDeleted"] = true;
        File.WriteAllText(metadata, changed.ToJsonString());
        await SendKey(Key.F5);
        require(Current().Id == "" && Index.SelectedItem == null && displayed == null &&
            !Descendants<TextBox>(Page).Any(), "refresh after removal clears selection without opening a neighbour");
        Index.SelectedItem = Index.Items.Cast<ReadingEntry>().Single(x => x.Id == "eagle/CODE1");
        await Settle();
    }

    private async Task Exercise(string output, string log, bool live)
    {
        void Note(string text) => File.AppendAllText(log, text + "\n");
        void Require(bool ok, string text)
        {
            if (!ok) throw new InvalidDataException(text);
            Note("PASS " + text);
        }
        Button FindAction(string phrase) => Descendants<Button>(Frame).First(x =>
            x.IsVisible && AutomationProperties.GetName(x).Contains(phrase));
        await Settle();
        Require(WindowStyle == WindowStyle.None && WindowChrome.GetWindowChrome(this)?.CaptionHeight == 49 &&
            WindowChrome.GetIsHitTestVisibleInChrome(MaximizeButton), "integrated chrome, hit testing and drag region");
        Require(Type.GetType("DesignAtlas.WorkspaceStore") == null && Type.GetType("DesignAtlas.MainWindow") == null &&
            Type.GetType("DesignAtlas.EagleReader") == null && typeof(LocalLibrary).GetField("Review",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic) == null,
            "no workspace entry point, private project notes, legacy receipt reader or database engine");
        var assembly = typeof(ReaderWindow).Assembly;
        Require(!assembly.GetTypes().Any(t => t.Namespace == "DesignAtlas" &&
                (t.Name.StartsWith("Element") || t.Name == "DesignElement")) &&
            !assembly.GetManifestResourceNames().Any(n => n.Contains(".elements.")),
            "no retired controls or resource bundle");
        Require(ReaderIndex.Resources.Length > 0 && ReaderIndex.Patterns.Length > 0 &&
            ReaderIndex.Examples.Length == 6, "research includes exhibition, materials, components and three ferry examples");
        Require(ComponentSheet.All.Count == 36 && ComponentSheet.All.All(c =>
            ComponentSheet.Match("html", c.Document) == c &&
            ComponentSheet.Match("html", c.Document + " ") == null &&
            ComponentSheet.Match("js", c.Document) == null &&
            ReaderIndex.Resources.Any(r => r.Id == "bootstrap-" + c.Key)), "all 36 use exact HTML and have catalog records");
        Require(ReaderIndex.Patterns.All(x => x.Links.All(id =>
            ReaderIndex.Resources.Any(r => id == "resource/" + r.Id)) &&
            (x.Examples ?? []).All(refId => ReaderIndex.Examples.Any(s => s.Reference == refId))),
            "all method links have targets");
        Require(MaterialSheet.All.Count == 13 && MaterialSheet.All.All(s =>
            MaterialSheet.Match("html", s.Document) == s &&
            MaterialSheet.Match("htm", s.Document.ReplaceLineEndings("\r\n")) == s &&
            MaterialSheet.Match("html", s.Document + " ") == null &&
            MaterialSheet.Match("js", s.Document) == null), "all thirteen exact samples and edited variants");
        Require(new[] { TopicTab, DailyTab, StudyTab, EagleTab }.All(b => b.IsVisible &&
            WindowChrome.GetIsHitTestVisibleInChrome(b)), "four direct destinations in the title strip");
        Note("title art pixels=" + (TitleMark.Source as BitmapSource)?.PixelWidth);
        Require(WithoutRepeatedTitle("2026-01-02 · 名称", "2026-01-02｜名称\n正文") == "正文" &&
            WithoutRepeatedTitle("名称", "名称不同\n正文") == "名称不同\n正文", "omit only a repeated headline");
        var citations = new TextBlock();
        WithLinks(citations, "封面原图　https://example.org/a · 内页原图　https://example.org/b 。", true);
        var citationList = citations.Inlines.OfType<System.Windows.Documents.Hyperlink>().ToList();
        Require(citationList.Count == 2 && citationList[0].ToolTip.ToString() == "https://example.org/a" &&
            citationList[1].ToolTip.ToString() == "https://example.org/b" &&
            ((System.Windows.Documents.Run)citationList[1].Inlines.FirstInline!).Text == "内页原图 ↗",
            "individual captions retain distinct destinations on the same host");
        Note($"non-client region: {Hit(Frame, 174, 24)} / {Hit(StudyTab)} / {Hit(MaximizeButton)}");
        Require(Hit(Frame, 174, 24) == 2 && Hit(StudyTab) == 1 && Hit(MaximizeButton) == 1,
            "Windows reports HTCAPTION for the grip and HTCLIENT for tabs and window controls");
        Note($"research topics={ReaderIndex.Entries(Shelf.Topics, researchData, null).Count()} works={researchData.Works.Count}" +
            $" daily={researchData.Issues.Count} verified={researchData.Issues.Count(x=>x.Verified)}");
        if (live)
        {
            Require(shelf == Shelf.Topics && Index.Items.Count > 0, "research directory found");
            await Snapshot(output, "topics");
            Require(Descendants<Image>(Page).Any(i => i.Source != null), "decoded topic plates");
            var reading = (Topic)((ReadingEntry)Index.SelectedItem).Content;
            Query.Text = reading.Works[1].Name;
            await Settle();
            Require(plates[reading.Code] == reading.Works[1].Id, "search selects a matching work within a topic");
            turnPage?.Invoke(1);
            await Settle();
            Switch(Shelf.Daily);
            await Settle();
            Switch(Shelf.Topics);
            await Settle();
            Require(plates[reading.Code] == reading.Works[2].Id && Query.Text == reading.Works[1].Name,
                "manual plate after a search survives leaving and reopening the section");
            for (int i = 0; i < 20; i++) turnPage?.Invoke(i % 2 == 0 ? -1 : 1);
            await Settle();
            Require(plates[reading.Code] == reading.Works[2].Id &&
                FindAction("放大查看").Content is Image { Source: not null } &&
                AutomationProperties.GetName(FindAction("放大查看")).EndsWith(reading.Works[2].Name),
                "twenty immediate turns keep the current picture and caption together");
            Query.Clear();
            turnPage?.Invoke(-reading.Works.FindIndex(w => w.Id == plates[reading.Code]));
            await Settle();
            await Press(FindAction("下一件作品"));
            await Settle();
            string id = ((Topic)((ReadingEntry)Index.SelectedItem).Content).Code;
            Require(plates[id] == ((Topic)((ReadingEntry)Index.SelectedItem).Content).Works[1].Id, "turn to next study");
            var opener = FindAction("放大查看");
            await Press(opener);
            await Snapshot(output, "enlarged");
            Require(dismiss != null && FullPage.IsVisible, "enlarged image opens in the same frame");
            var view = Descendants<ScrollViewer>(FullPage).First();
            var plate = (Image)view.Content;
            await Press(FindAction("放大至 2 倍"));
            await Settle();
            Require(Math.Abs(Math.Max(plate.ActualWidth/view.ActualWidth, plate.ActualHeight/view.ActualHeight) - 2) < .02 &&
                Math.Max(view.ScrollableHeight, view.ScrollableWidth) > 0, "2x detail zoom has a scrollable extent");
            view.ScrollToEnd();
            await Settle();
            Require(view.ScrollableHeight < 1 || view.VerticalOffset >= view.ScrollableHeight - 1,
                "magnification can pan to the end");
            await Press(FindAction("适应窗口"));
            await Settle();
            Require(view.ScrollableHeight == 0 && view.ScrollableWidth == 0, "fit clears both scroll axes");
            await SendKey(Key.Escape);
            Require(opener.IsVisible && !FullPage.IsVisible && ReferenceEquals(FocusManager.GetFocusedElement(this), opener),
                "Escape returns to the same image with its logical focus");
            Note("focus after image: " + LogicalFocus());
            Width = 940; Height = 640;
            await Snapshot(output, "topics-small");
            var last = Descendants<Button>(Page).Last(b => b.Content is Image);
            Require(last.TranslatePoint(default, Frame).Y + last.ActualHeight < Frame.ActualHeight,
                "the lower edge of the last thumbnail remains visible at 940 by 640");
            await Press(FindAction("放大图版"));
            await SendKey(Key.Escape);
            Require(ReferenceEquals(FocusManager.GetFocusedElement(this), FindAction("放大图版")),
                "second trigger for the same picture receives its own focus");
            if (reading.Article.Length > 0)
            {
                turnPage?.Invoke(reading.Works.Count - 2);
                await Settle();
                var read = FindAction("读专题长文");
                await Press(read);
                await Snapshot(output, "article-small");
                Require(Current().Offset > 250, "a long read starts beneath the entire set of plates");
                var articlePage = (ScrollViewer)Page.Content;
                articlePage.ScrollToEnd();
                await Settle();
                await Press(FindAction("回到图版"));
                await Settle();
                Note($"Return from end of topic: {LogicalFocus()} offset={Current().Offset}");
                Require(Current().Offset < 1 && ReferenceEquals(FocusManager.GetFocusedElement(this),read)
                    && plates[reading.Code] == reading.Works[^1].Id,
                    "the last plate still returns to the reading button when its next arrow is disabled");
            }
            Width = 1296; Height = 856;
            Switch(Shelf.Daily);
            await Snapshot(output, "daily");
            Require((Index.SelectedItem as ReadingEntry)?.Content is DailyIssue { Verified: true },
                "verified daily issue is readable");
            if (Index.Items.Count > 1)
            {
                Index.SelectedIndex = 1;
                await Snapshot(output, "daily-previous");
                var sourceLine = SourceLink("https://example.org/plate","https://example.org/plate");
                var reference = sourceLine!.Inlines.OfType<System.Windows.Documents.Hyperlink>().Single();
                Require(reference.Inlines.OfType<System.Windows.Documents.Run>().Single().Text == "图版出处   ↗   example.org" &&
                    (string)reference.ToolTip == "https://example.org/plate", "a URL used as a caption keeps the source host once");
            }
            Note($"phase reports={reports.Count} unread={unreadReports}");
            if (reports.Count > 0)
            {
                var article = reports.FirstOrDefault(x => x.Body.Contains("../../examples/crossing/print/")) ?? reports[0];
                SelectShelf(Shelf.Studies, new Position("study/" + article.Id, "", ""));
                await Snapshot(output, "study-text");
                Require(example == null && Descendants<TextBlock>(Page).Any(x => x.Text == article.Title),
                    "curated stage reading without loading executable content");
                if (studyLinks.TryGetValue("study/print", out var open))
                {
                    open.BringIntoView();
                    await Settle();
                    double before = Current().Offset;
                    await Press(open);
                    await Settle();
                    await SendKey(Key.Escape);
                    var restored = studyLinks["study/print"];
                    Note($"focus after report link: {LogicalFocus()} / offsets {before:0.0} {Current().Offset:0.0}");
                    Require(Current().Id == "study/" + article.Id && ReferenceEquals(
                        FocusManager.GetFocusedElement(this), restored) && restored.TranslatePoint(default, Page).Y >= 0 &&
                        restored.TranslatePoint(default, Page).Y + restored.ActualHeight <= Page.ActualHeight + 1,
                        "report to paper and back restores the visible link on the original article");
                    await Snapshot(output, "study-return");
                }
                SelectShelf(Shelf.Studies, new Position("study/crossing", "", ""));
            }
        }
        else
        {
            Require(shelf == Shelf.Studies, "no local research falls back to the built-in study");
            int cases = await EagleLibraryChecks.Run(Path.Combine(output, "eagle-cases"));
            Note("Eagle fixture assertions=" + cases);
            Switch(Shelf.Daily);
            Require(Index.Items.Count == 0 && Page.Content != null, "missing daily is explicit");
            string staged = Directory.CreateDirectory(Path.Combine(root, "reader-studies")).FullName;
            File.WriteAllText(Path.Combine(staged, "2026-12-29-normal.md"), "# 阶段成果\n\n只显示文本 <script>void(0)</script>");
            File.WriteAllText(Path.Combine(staged, "2026-12-29-no-heading.md"), "无标题");
            File.WriteAllText(Path.Combine(staged, "2026-01-99-not-a-date.md"), "# 无效日期\n\n测试");
            File.WriteAllText(Path.Combine(staged, "editor-draft.md"), "# 草稿\n\n不在列表");
            var pendingPath = Directory.CreateDirectory(Path.Combine(root, "daily-pending")).FullName;
            File.WriteAllText(Path.Combine(pendingPath, "2026-12-18.json"), "{}");
            var dailyPath = Directory.CreateDirectory(Path.Combine(root, "daily-synced")).FullName;
            File.WriteAllText(Path.Combine(dailyPath, "2026-12-19.json"), "{}");
            Directory.CreateDirectory(Path.Combine(root, "topics", "L01"));
            var synthetic = ReaderIndex.LoadResearch(root);
            Require(synthetic.Reports.Count == 1 && synthetic.Skipped == 1 &&
                synthetic.Reports[0].Title == "阶段成果", "explicitly named phase reports only");
            Require(synthetic.Library.Issues.Count == 1 && !ReaderIndex.Entries(Shelf.Daily, synthetic.Library, null).Any()
                && synthetic.Library.TopicErrors == 0, "pending records, unverified daily text and private pilots stay out");
            string repeat = "[青屿轮渡 · 停航公告](../../examples/crossing/print/index.html)";
            reports.Add(new StudyReport("two", "2026-01-01", "同一链接两次", repeat + "\n\n同一页\n\n" + repeat));
            SelectShelf(Shelf.Studies, new Position("study/two", "", ""));
            await Settle();
            Button Second() => Descendants<Button>(Page).Last(b => AutomationProperties.GetName(b).Contains("停航公告"));
            await Press(Second());
            await Settle();
            await SendKey(Key.Escape);
            Require(ReferenceEquals(FocusManager.GetFocusedElement(this), Second()),
                "second occurrence of an identical link keeps its own focus");
            await OpenFocusedLink();
            Require(Current().Id == "study/print", "Enter reopens from a repeated link");
            await SendKey(Key.Escape);
            Require(ReferenceEquals(FocusManager.GetFocusedElement(this), Second()),
                "another return keeps the same occurrence");
            for (int change = 0; change < 6; change++)
            {
                SelectShelf(Shelf.Studies, new Position(change % 2 == 0 ? "study/print" : "study/crossing", "", ""));
                await Dispatcher.Yield(DispatcherPriority.Background);
                Switch(Shelf.Daily);
            }
            await Settle();
            Require(example == null && !Descendants<WebView2>(Frame).Any(),
                "immediate navigation away discards pending cases and their browser controls");
        }
        await CheckExhibition(output, Require);
        Switch(Shelf.Daily);
        var earlierRefresh = ReloadResearch(false);
        SelectShelf(Shelf.Studies, new Position("study/crossing", "", ""));
        var session = example;
        await earlierRefresh;
        await Settle();
        Require(session != null && ReferenceEquals(session, example), "newly opened study survives an earlier refresh");
        await Snapshot(output, "study");
        var core = example!.Browser!;
        Require(!core.Settings.IsWebMessageEnabled && !core.Settings.AreHostObjectsAllowed, "no web messages or host objects");
        var rejection = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void Attempt(object? sender, CoreWebView2NavigationStartingEventArgs args) => rejection.TrySetResult(args.Cancel);
        core.NavigationStarting += Attempt;
        core.Navigate("data:text/plain,not-the-study");
        Require(await rejection.Task.WaitAsync(TimeSpan.FromSeconds(4)), "navigation to a second document is cancelled");
        core.NavigationStarting -= Attempt;
        Require((await core.ExecuteScriptAsync("document.querySelector('#passenger-view').innerText")).Contains("16:40"),
            "initial departure is visible");
        await core.ExecuteScriptAsync("document.querySelector('#disruption').click();document.querySelector('#station').click()");
        await Snapshot(output, "study-station");
        Width = 940; Height = 640;
        await Snapshot(output, "study-compact");
        Width = 1296; Height = 856;
        string table = await core.ExecuteScriptAsync("document.querySelector('#station-view').innerText");
        Require(table.Contains("17:00") && table.Contains("16:40"), "station retains the cancelled trip and its successor");
        await Press(FindAction("查看设计思路"));
        await Snapshot(output, "explanation");
        Require(dismiss != null && Descendants<TextBlock>(Page).Any(t => t.Text.Contains("误用")),
            "explanation opens over the running study");
        await Press(FindAction("返回案例"));
        await Settle();
        Require(example?.Browser == core && await core.ExecuteScriptAsync(
            "document.querySelector('#disruption').checked && !document.querySelector('#station-view').hidden") == "true",
            "return keeps the exact crossing interaction and browser");
        Query.Text = "青屿";
        Require(Current().Id == "study/crossing" && example?.Browser == core,
            "a matching filter does not restart the study");
        Index.SelectedItem = Index.Items.Cast<ReadingEntry>().Single(x => x.Id == "study/print");
        await Snapshot(output, "notice");
        Require(example?.Browser?.Settings.IsScriptEnabled == false && (await example.Browser.ExecuteScriptAsync(
            "document.body.innerText")).Contains("17:00"), "printed notice uses the script-free packaged document");
        SelectShelf(Shelf.Studies, new Position("study/bootstrap", "Bootstrap", ""));
        await Snapshot(output, "bootstrap-gallery");
        Require(example?.Browser?.Settings.IsScriptEnabled == true &&
            await example.Browser.ExecuteScriptAsync(
                "document.documentElement.dataset.host==='reader' && bootstrap.Modal.VERSION==='5.3.9' && JSON.parse(document.querySelector('#samples').textContent).length===36 && !!document.querySelector('.accordion')") == "true",
            "gallery starts offline with the packaged Bootstrap runtime and all entries");
        Query.Text = "永远没有这一条-xqz";
        Require(Index.Items.Count == 0 && Page.Content != null && example == null,
            "no match state replaces old result and closes the page");
        Query.Text = "停航";
        Require(Index.Items.Count > 0, "query by design problem");
        Index.SelectedItem = Index.Items.Cast<ReadingEntry>().Single(x => x.Id == "pattern/next-departure");
        await Snapshot(output, "method");
        Require(Descendants<TextBlock>(Page).Any(t => t.Text.Contains("Ant Design")),
            "method includes the source inline");
        await Press(FindAction("停航公告"));
        await Settle();
        Require(Current().Id == "study/print" && ReturnBar.IsVisible, "open linked notice");
        await Press(ReturnButton);
        await Settle();
        Require(shelf == Shelf.Studies && Current().Id == "pattern/next-departure" &&
            Query.Text == "停航" && trail.Count == 0, "return restores the precise record and query");
        Note("focus after link: " + LogicalFocus());
        Require(ReferenceEquals(FocusManager.GetFocusedElement(this), FindAction("停航公告")),
            "return restores the precise source link, not the selected list row");
        await OpenFocusedLink();
        Require(Current().Id == "study/print" && example?.Browser?.Settings.IsScriptEnabled == false,
            "routed Enter on the restored trigger reopens the same paper");
        await SendKey(Key.Escape);
        Require(Current().Id == "pattern/next-departure" && Query.Text == "停航",
            "second exit still restores the first filter");
        if (!live) AddPageFixtures(output);
        await Press(EagleTab);
        await Settle();
        int count = eagle!.Items.Count;
        Note($"Eagle items={count} images={eagle.Items.Count(x=>x.IsImage)} skipped={eagle.Skipped}");
        Require(count > 0 && Index.Items.Count == count, "read-only Eagle entries");
        await Snapshot(output, "eagle");
        Require(Descendants<Image>(Page).Any(i => i.Source != null), "original Eagle image");
        var imageEntry = (ReadingEntry)Index.SelectedItem;
        Require(Descendants<Image>(Index).Any(i => i.Source != null), "visible Eagle thumbnails");
        var eagleButton = FindAction("放大查看");
        await Press(eagleButton);
        await SendKey(Key.Escape);
        Require(ReferenceEquals(FocusManager.GetFocusedElement(this), eagleButton) && Current().Id == imageEntry.Id,
            "the Eagle image returns focus to its own entry");
        Folders.SelectedItem = "每日研究";
        await Settle();
        Require(Index.Items.Count > 0 && Index.Items.Cast<ReadingEntry>().All(x => ((EagleItem)x.Content).Folder == "每日研究"),
            "Eagle folder scope");
        await Snapshot(output, "eagle-text");
        Folders.SelectedIndex = 0;
        Query.Text = imageEntry.Title;
        if (live)
        {
            var countImages = Descendants<Image>(Index).Count(i => i.Source != null);
            Note("mounted thumbnails just after filter=" + countImages);
        }
        Query.Text = "xqzz-missing-922337";
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(Index.Items.Count == 0 && !Descendants<Image>(Page).Any(), "a stale async image cannot replace an empty result");
        Query.Clear();
        await Settle();
        if (!live)
        {
            Index.SelectedItem = Index.Items.Cast<ReadingEntry>().Single(x => x.Id == "eagle/CODE1");
            await Settle();
            Require(example == null && Descendants<TextBox>(Page).Any(t => t.IsReadOnly && t.Text.Contains("fold")),
                "unknown code has a read-only text preview");
            await CheckDocuments(output, Require, FindAction);
        }
        else
        {
            var assets = eagle.Items.Where(x => x.Tags.Contains("Bootstrap 5.3.9")).ToArray();
            if (assets.Length > 0)
            {
                var keys = new HashSet<string>();
                string modalId = "";
                foreach (var asset in assets)
                {
                    var preview = await eagle.PreviewAsync(asset);
                    var sheet = ComponentSheet.Match(asset.Extension, preview.Text);
                    Require(sheet != null && keys.Add(sheet.Key), "unique readable component sheet " + asset.Id);
                    if (sheet!.Key == "modal") modalId = asset.Id;
                }
                Require(keys.Count == 36, "real collection covers the packaged gallery");
                await CheckComponent(output, FindAction, Require, modalId);
            }
            var collection = eagle.Items.Where(x => x.Tags.Contains("Atlas Materials 01")).ToArray();
            if (collection.Length > 0)
            {
                var exact = new Dictionary<string, EagleItem>();
                int pictures = 0;
                foreach (var item in collection)
                {
                    var preview = await eagle.PreviewAsync(item);
                    if (item.IsImage && preview.Image != null) { pictures++; continue; }
                    var match = MaterialSheet.Match(item.Extension, preview.Text);
                    Require(match != null && exact.TryAdd(match.Id, item), "recognized material " + item.Name);
                }
                Require(exact.Count == 9 && pictures == 4, "real library holds nine recognized samples and four decoded pictures");
                var earlier = (await eagle.PreviewAsync(exact["motion-animate"])).Text.ReplaceLineEndings("\n");
                var motion = MaterialSheet.All.Single(m => m.Id == "motion-animate");
                if (earlier != motion.Document)
                    Require(MaterialSheet.Match("html", earlier) == motion && MaterialSheet.Match("html", earlier + " ") == null &&
                        MaterialSheet.Match("html", earlier.Replace("<title>", "<Title>")) == null,
                        "only the known previous edition is paired with the corrected specimen");
                await CheckMaterialSource(output, FindAction, Require, exact["motion-animate"].Id);
            }
        }
        string prior = Current().Id;
        await Press(StudyTab);
        await Settle();
        Require(shelf == Shelf.Studies && Current().Id == "pattern/next-departure" && Query.Text == "停航",
            "restore last reading in a different section");
        await Press(EagleTab);
        await Settle();
        Require(shelf == Shelf.Eagle && Current().Id == prior, "restore last material by ID");
        await Press(Refresh);
        await Settle();
        Require(Current().Id == prior, "refresh keeps material selection");
        Width = 940; Height = 610;
        await Snapshot(output, "eagle-small");
        if (live) await CheckCompactMotion(output, Require, Note);
        Require(EagleTab.TranslatePoint(default, Frame).X + EagleTab.ActualWidth < Refresh.TranslatePoint(default, Frame).X,
            "window controls do not overlap tabs at minimum size");
        await Press(MaximizeButton);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(WindowState == WindowState.Maximized && AutomationProperties.GetName(MaximizeButton) == "还原",
            "maximize button and accessible restore name");
        await Press(MaximizeButton);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Require(WindowState == WindowState.Normal && AutomationProperties.GetName(MaximizeButton) == "最大化",
            "restore returns to the original window");
        Note("DONE");
    }
}
#endif
