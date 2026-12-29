using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace DesignAtlas;

internal partial class ReaderWindow
{
    private MaterialSheet? currentMaterial;
    private ComboBox? materialPicker;
    private bool showingEagleSample;

    private async Task ShowEagle(EagleItem item, CancellationToken token)
    {
        var library = eagle;
        if (library == null) return;
        Page.Content = Empty("正在读取这一件素材…");
        EaglePreview preview;
        try { preview = await library.PreviewAsync(item, 2400, false, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        if (token.IsCancellationRequested || !ReferenceEquals(eagle, library)) return;
        if (preview.Image == null && preview.Text.Length == 0)
        {
            Page.Content = Empty(preview.Status + "。按 F5 重新读取素材。");
            return;
        }
        var page = Paper(out var body, item.IsImage ? 1060 : 800, 34);
        Func<bool, Task>? openSample = null;
        bool web = item.Extension is "html" or "htm";
        string label = web ? "HTML 文档" : preview.Image == null ? preview.Status :
            item.Extension.ToUpperInvariant() + (item.Extension == "gif" ? " 首帧" : " 静态图") + "    ·    点图放大";
        body.Children.Add(Print($"Eagle     /     {item.Folder}     /     {label}", 14, Accent, true));
        body.Children.Add(Headline(item.Name, 28, 8, 13));
        if (preview.Image is { } bitmap)
        {
            var plate = Plate(bitmap, item.Name, 660);
            body.Children.Add(plate);
            void Size() => plate.MaxHeight = Math.Clamp(page.ActualHeight - 206, 280, 760);
            Size();
            page.SizeChanged += (_, _) => Size();
        }
        else if (item.Extension is "txt" or "md" && preview.Text.Length < 64_000 && preview.Text.Count(c => c == '\n') < 600)
            Prose(body, WithoutRepeatedTitle(item.Name, preview.Text));
        else
        {
            var sheet = ComponentSheet.Match(item.Extension, preview.Text);
            var material = sheet == null ? MaterialSheet.Match(item.Extension, preview.Text) : null;
            bool revised = material != null && material.Document != preview.Text.ReplaceLineEndings("\n");
            var counterpart = sheet != null ? ReaderIndex.Bootstrap :
                material != null ? ReaderIndex.Materials : ReaderIndex.Counterpart(item.Extension, preview.Text);
            Func<bool, Task>? show = null;
            if (web)
            {
                string note = sheet != null
                    ? "下方是可复用的组件片段。效果来自与原件匹配的内置副本。"
                    : revised
                    ? "Eagle 保存的是首版。试用与「取用当前示例」采用修订版，修复了连续开合后减弱动态效果时图注停在半透明的问题。原件未改动。"
                    : material != null
                    ? "效果来自与原件匹配的内置试样。展开试样中的「取用当前示例」可查看随参数变化的代码。"
                    : counterpart != null
                    ? "全文与内置案例一致。打开的是随程序提供的副本。"
                    : "可查看单文件中的排版和 CSS 动画。脚本、外部资源和页面交互已关闭。";
                body.Children.Add(Print(note, 14, Muted));
                string title = sheet != null ? "试用内置组件  ·  " + sheet.Name :
                    material != null ? "试用内置材料  ·  " + material.Name :
                    counterpart != null ? "预览内置案例  ·  " + counterpart.Name : "预览 HTML 与 CSS";
                var play = ActionButton(title + "  →", () => { });
                show = automatic =>
                {
                    if (token.IsCancellationRequested || !ReferenceEquals(library, eagle)) return Task.CompletedTask;
                    double offset = page.VerticalOffset;
                    void ClosePreview()
                    {
                        example?.Dispose();
                        example = null;
                        dismiss = null;
                        showingEagleSample = false;
                        Page.Content = page;
                        page.ScrollToVerticalOffset(offset);
                        play.Focus();
                    }
                    dismiss = ClosePreview;
                    showingEagleSample = true;
                    return Embedded(counterpart, token, counterpart == null ? preview.Text : null, ClosePreview, sheet, material, automatic, revised);
                };
                play.Click += (_, _) => pending = show(false);
                body.Children.Add(play);
            }
            else body.Children.Add(Print("只读文本。独立脚本和代码片段不会运行。", 14, Muted, after: 9));
            TextBox SourceText()
            {
                var source = new TextBox
                {
                    IsReadOnly = true, IsReadOnlyCaretVisible = true,
                    Text = sheet?.Code ?? EagleLibrary.RedactLocalPaths(preview.Text),
                    FontFamily = new FontFamily("Cascadia Mono, Consolas, Microsoft YaHei UI"), FontSize = 14,
                    Background = LocalMedia.Solid("#16283D"), Foreground = LocalMedia.Solid("#F5F8EF"),
                    Padding = new Thickness(18), Margin = new Thickness(0, 8, 0, 12),
                    TextWrapping = TextWrapping.NoWrap, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 476
                };
                AutomationProperties.SetName(source, item.Name + " 只读文本");
                return source;
            }
            if (material == null) body.Children.Add(SourceText());
            else
            {
                // Avoid laying out encoded fonts and full libraries until the original source is requested.
                var code = new Expander { Header = "原件 HTML 源码", Margin = new Thickness(0, 12, 0, 4) };
                code.Expanded += (_, _) => code.Content ??= SourceText();
                body.Children.Add(code);
            }
            if (sheet != null || material != null) openSample = show;
        }
        body.Children.Add(Line(17, 10));
        if (item.Annotation.Length > 0)
        {
            var annotation = Print("", 15, Muted, after: 5);
            WithLinks(annotation, item.Annotation);
            body.Children.Add(annotation);
        }
        if (item.Tags.Length > 0) body.Children.Add(Print(string.Join("    ·    ", item.Tags), 14, Accent, before: 4));
        if (SourceLink(item.Url, "查看来源") is { } link) body.Children.Add(link);
        if (openSample == null) { Page.Content = page; return; }
        // Let keyboard navigation pass intermediate rows without starting a browser for each one.
        try { await Task.Delay(110, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
        await openSample(true);
    }

    private Task ShowStudy(StudyExample study, CancellationToken token, bool resume)
    {
        if (ReferenceEquals(study, ReaderIndex.Materials))
        {
            if (!resume || currentMaterial == null) currentMaterial = MaterialSheet.For(Query.Text, currentMaterial);
            return Embedded(study, token, null, null, material: currentMaterial);
        }
        return Embedded(study, token, null, null);
    }

    private async Task Embedded(StudyExample? sample, CancellationToken token, string? external, Action? close,
        ComponentSheet? sheet = null, MaterialSheet? material = null, bool automatic = false, bool revised = false)
    {
        if (token.IsCancellationRequested) return;
        var panel = new DockPanel();
        var bar = new DockPanel { Margin = new Thickness(11, 3, 11, 4) };
        var stage = new Grid { Background = Mat, ClipToBounds = true };
        var host = new Grid();
        stage.Children.Add(host);
        var status = new StackPanel { VerticalAlignment = VerticalAlignment.Center, MaxWidth = 420 };
        var message = Print("", 16, Muted, after: 12);
        var retry = ActionButton("重新加载", () => { });
        retry.Click += (_, _) => pending = Launch();
        var method = ReaderIndex.Patterns.FirstOrDefault(p => sample != null && p.Examples?.Contains(sample.Reference) == true);
        if (close != null)
        {
            var back = ActionButton(automatic ? "资料与源码  →" : "←  返回 Eagle 源码", close);
            DockPanel.SetDock(back, automatic ? Dock.Right : Dock.Left);
            bar.Children.Add(back);
            if (!automatic) back.Loaded += (_, _) => back.Focus();
        }
        else if (material != null)
        {
            var picker = new ComboBox
            {
                ItemsSource = MaterialSheet.All, SelectedItem = material, DisplayMemberPath = nameof(MaterialSheet.Label),
                MinWidth = 252, MaxWidth = 345, VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 2, 8, 2), MinHeight = 34, MaxDropDownHeight = 470
            };
            AutomationProperties.SetName(picker, "切换设计材料");
            materialPicker = picker;
            picker.SelectionChanged += (_, _) =>
            {
                if (token.IsCancellationRequested || picker.SelectedItem is not MaterialSheet chosen ||
                    ReferenceEquals(material, chosen)) return;
                currentMaterial = material = chosen;
                pending = Launch();
            };
            DockPanel.SetDock(picker, Dock.Left);
            bar.Children.Add(picker);
        }
        else if (method != null && (!trail.TryPeek(out var origin) || origin.Position.Id != "pattern/" + method.Id))
        {
            var explain = ActionButton("查看设计思路  →", () => { });
            DockPanel.SetDock(explain, Dock.Right);
            bar.Children.Add(explain);
            explain.Click += (_, _) =>
            {
                if (dismiss != null) { Back(); return; }
                var article = MethodPage(method, false);
                article.Background = LocalMedia.Solid("#FFFDF9");
                host.Visibility = Visibility.Hidden;
                stage.Children.Add(article);
                void Change(string label)
                {
                    explain.Content = label;
                    AutomationProperties.SetName(explain, label);
                }
                Change("←  返回案例");
                dismiss = () =>
                {
                    stage.Children.Remove(article);
                    host.Visibility = Visibility.Visible;
                    dismiss = null;
                    Change("查看设计思路  →");
                    explain.Focus();
                };
                article.Focus();
            };
        }
        var note = new TextBlock
        {
            Text = sample == null ? "仅显示 HTML 和 CSS    ·    禁用脚本和外部资源" :
                revised ? "Eagle    /    修订试样    ·    " + material!.Name :
                close != null && (sheet != null || material != null) ? "Eagle    /    内置试样    ·    " + (sheet?.Name ?? material?.Name) :
                material != null ? "离线试用    /    示例与许可在下方" :
                ReferenceEquals(sample, ReaderIndex.Exhibition) ? "同一场展览    /    换版式，保留选中的场次和图版" :
                ReferenceEquals(sample, ReaderIndex.Fare) ? "模拟票价    /    更换票种，再核对附加项" :
                ReferenceEquals(sample, ReaderIndex.Bootstrap) ? "Bootstrap 5.3.9    /    试用与代码" :
                ReferenceEquals(sample, ReaderIndex.Notice) ? "模拟样张    /    A3 纸面公告" :
                "虚构船期    /    切换乘客与站务，再模拟停航",
            TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 12, 0), FontSize = 13, Foreground = Muted
        };
        bar.Children.Add(note);
        DockPanel.SetDock(bar, close != null || material != null ? Dock.Top : Dock.Bottom);
        panel.Children.Add(bar);
        panel.Children.Add(stage);
        Page.Content = panel;
        status.Children.Add(message);
        status.Children.Add(retry);
        host.Children.Add(status);
        Task Launch()
        {
            if (token.IsCancellationRequested) return Task.CompletedTask;
            example?.Dispose();
            example = new StudyPreview(host, (text, error) =>
            {
                message.Text = text;
                retry.Visibility = error ? Visibility.Visible : Visibility.Collapsed;
                status.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            });
            return example.StartAsync(profile, sample, external, sheet, material);
        }
        await Launch();
    }
}
