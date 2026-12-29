using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesignAtlas;

internal partial class ReaderWindow
{
    private static readonly Brush Ink = LocalMedia.Solid("#182C43"), Accent = LocalMedia.Solid("#164B88"),
        Muted = LocalMedia.Solid("#506072"), Rubric = LocalMedia.Solid("#AB4227"),
        Rule = LocalMedia.Solid("#D1D8DD"), Mat = LocalMedia.Solid("#E9EBED");
    private static readonly FontFamily BookFace =
        new("Georgia, Noto Serif SC, Songti SC, SimSun, Microsoft YaHei UI");
    private static readonly Regex Links = new(
        @"\[([^\]\r\n]{1,120})\]\((https://[^\s)]+)\)|https://[^\s<>""，。；）】、]+",
        RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);

    private static TextBlock Print(string text, double size = 16, Brush? color = null, bool strong = false,
        double before = 0, double after = 0)
    {
        return new TextBlock
        {
            Text = text, TextWrapping = TextWrapping.Wrap, Foreground = color ?? Ink,
            FontSize = size, LineHeight = Math.Ceiling(size * (size > 22 ? 1.37 : 1.65)),
            FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
            Margin = new Thickness(0, before, 0, after)
        };
    }

    private static TextBlock Headline(string title, int size = 34, double before = 7, double after = 16)
    {
        var text = Print(title, size, Ink, true, before, after);
        text.FontFamily = BookFace;
        return text;
    }

    private static UIElement Empty(string sentence)
    {
        var text = Print(sentence, 16, Muted);
        text.VerticalAlignment = VerticalAlignment.Center;
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.MaxWidth = 440;
        text.Margin = new Thickness(25);
        return text;
    }

    private static Border Line(double above = 14, double below = 14) =>
        new() { Height = 1, Background = Rule, Margin = new Thickness(0, above, 0, below) };

    private Button ActionButton(string text, Action click, string? accessible = null)
    {
        var button = new Button
        {
            Content = text, Foreground = Accent, FontSize = 14, FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Left,
            Style = (Style)FindResource("QuietButton"), Padding = new Thickness(9, 7, 9, 7)
        };
        AutomationProperties.SetName(button, accessible ?? text);
        button.Click += (_, _) => click();
        return button;
    }

    private static bool SourceUri(string value, out Uri? link)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps &&
            uri.HostNameType == UriHostNameType.Dns && !uri.IsLoopback && uri.UserInfo.Length == 0 &&
            uri.Host.Contains('.') && uri.IsDefaultPort)
        { link = uri; return true; }
        link = null;
        return false;
    }

    private static Hyperlink Citation(Uri uri, string caption)
    {
        var link = new Hyperlink(new Run(caption)) { Foreground = Accent, ToolTip = uri.AbsoluteUri };
        link.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose(); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException
                or NotSupportedException)
            {
                MessageBox.Show("未能打开浏览器。\n" + uri.AbsoluteUri, "查看出处");
            }
        };
        return link;
    }

    private static TextBlock? SourceLink(string url, string caption = "原作出处")
    {
        if (!SourceUri(url, out var uri)) return null;
        if (SourceUri(caption, out _)) caption = "图版出处";
        var line = Print("", 14, before: 6, after: 4);
        line.Inlines.Add(Citation(uri!, caption + "   ↗   " + uri!.IdnHost));
        return line;
    }

    private static void WithLinks(TextBlock target, string text, bool sourceList = false)
    {
        int pos = 0;
        var shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in Links.Matches(text))
        {
            bool titled = match.Groups[2].Success;
            string raw = titled ? match.Groups[2].Value : match.Value;
            if (!SourceUri(raw, out var uri)) continue;
            string before = text[pos..match.Index];
            string caption = titled ? match.Groups[1].Value : uri!.IdnHost;
            if (sourceList && !titled && before.EndsWith('　'))
            {
                int nameAt = before.LastIndexOf('·') + 1;
                string name = before[nameAt..].Trim();
                if (name.Length is > 0 and <= 25)
                {
                    before = nameAt > 0 ? before[..nameAt] + " " : "";
                    caption = name + (shown.Add(uri!.IdnHost) ? " · " + uri.IdnHost : "");
                }
            }
            if (before.Length > 0) target.Inlines.Add(new Run(before));
            target.Inlines.Add(Citation(uri!, caption + " ↗"));
            pos = match.Index + match.Length;
        }
        if (pos < text.Length) target.Inlines.Add(new Run(text[pos..]));
    }

    private static string WithoutRepeatedTitle(string name, string body)
    {
        int end = body.IndexOf('\n');
        if (end is < 1 or > 380) return body;
        static string Simplify(string text) => string.Concat(text.TrimStart('#')
            .Where(c => c is not ('·' or '｜' or '|') && !char.IsWhiteSpace(c)));
        return Simplify(name) == Simplify(body[..end]) ? body[(end + 1)..] : body;
    }

    private static void Prose(StackPanel paper, string body, bool skipTitle = false)
    {
        string clean = EagleLibrary.RedactLocalPaths(body).ReplaceLineEndings("\n");
        foreach (var source in clean.Split('\n'))
        {
            string text = source.Trim();
            if (text.Length == 0 || (skipTitle && text.StartsWith("# "))) continue;
            bool list = text.StartsWith("- ") || text.StartsWith("* ");
            bool numbered = text.Length >= 3 && char.IsDigit(text[0]) && text[1] is '.' or '、';
            bool heading = text.StartsWith('#') || numbered ||
                (!list && text.Length <= 16 && !text.Contains('。') && !text.Contains('：') && !text.StartsWith('['));
            text = text.TrimStart('#').Trim().Replace("**", "");
            if (list) text = text[2..];
            int split = text.IndexOf('：');
            bool label = list && split is > 0 and <= 12;
            bool sourceList = label && text[..split] is "出处" or "来源";
            var line = Print("", heading ? 20 : 16, Ink, heading, heading ? 19 : 3, heading ? 9 : 10);
            if (label)
            {
                line.Inlines.Add(new Run(text[..(split + 1)]) { FontWeight = FontWeights.SemiBold, Foreground = Accent });
                text = text[(split + 1)..].TrimStart();
            }
            else if (list) line.Inlines.Add(new Run("•  ") { Foreground = Rubric });
            WithLinks(line, text, sourceList);
            paper.Children.Add(line);
        }
    }

    private static ScrollViewer Paper(out StackPanel body, double width = 764, double gutter = 38)
    {
        body = new StackPanel { MaxWidth = width, Margin = new Thickness(gutter, 31, gutter, 70) };
        return new ScrollViewer
        {
            Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = false,
            Padding = new Thickness(0), Focusable = true
        };
    }

    private static void Paragraph(StackPanel body, string label, string text)
    {
        body.Children.Add(Print(label, 14, Rubric, true, 17, 4));
        body.Children.Add(Print(text, 17, after: 6));
    }

    private static void ArticleOpening(StackPanel body, string section, string date, string name)
    {
        var row = new DockPanel();
        var label = Print(section, 15, Accent, true);
        label.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(label, Dock.Left);
        row.Children.Add(label);
        string stamp = date;
        if (DateOnly.TryParseExact(date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.None, out var day))
            stamp = day.ToString("yyyy.MM.dd    dddd", System.Globalization.CultureInfo.GetCultureInfo("zh-CN"));
        var dateline = Print(stamp, 14, Muted);
        dateline.TextAlignment = TextAlignment.Right;
        row.Children.Add(dateline);
        body.Children.Add(row);
        body.Children.Add(Line(9, 16));
        body.Children.Add(Headline(name, 34, 0, 18));
    }

    private void Display(ReadingEntry item, bool resume = false)
    {
        StopDisplay();
        displayed = item;
        render = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var token = render.Token;
        pending = item.Content switch
        {
            Topic topic => ShowTopic(topic, token, resume),
            DailyIssue daily => ShowDaily(daily, token),
            StudyReport report => ShowReport(report),
            EagleItem material => ShowEagle(material, token),
            StudyExample sample => ShowStudy(sample, token, resume),
            DesignPattern pattern => ShowMethod(pattern),
            _ => throw new InvalidOperationException("未知的研究条目")
        };
    }

    private Task ShowReport(StudyReport report)
    {
        Page.Content = Paper(out var body);
        ArticleOpening(body, "阶段成果", report.Date, report.Title);
        foreach (string block in report.Body.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            // Accept only exact built-in links. Never resolve a path supplied in an article.
            var target = ReaderIndex.Examples.FirstOrDefault(s => block.Trim() ==
                "[" + s.Name + "](../../" + s.Reference.Replace("README.md", s.File) + ")");
            if (target != null)
                body.Children.Add(StudyLink(target));
            else Prose(body, block);
        }
        return Task.CompletedTask;
    }

    private Task ShowMethod(DesignPattern method)
    {
        Page.Content = MethodPage(method, true);
        return Task.CompletedTask;
    }

    private ScrollViewer MethodPage(DesignPattern method, bool showExamples)
    {
        var page = Paper(out var body);
        body.Children.Add(Print("组合方法     /     " + string.Join("    ·    ", method.Tags.Take(3)), 14, Accent, true));
        body.Children.Add(Headline(method.Name));
        body.Children.Add(Print(method.Use, 18, Muted, after: 8));
        if (showExamples && method.Examples?.Length > 0)
        {
            var actions = new WrapPanel();
            foreach (var study in ReaderIndex.Examples.Where(s => method.Examples.Contains(s.Reference)))
                actions.Children.Add(StudyLink(study));
            body.Children.Add(actions);
        }
        body.Children.Add(Line());
        body.Children.Add(Print(method.Principle, 18));
        Paragraph(body, "容易误用的场合", method.Avoid);
        Paragraph(body, "换一次排法，怎样核对", method.Check);
        if (SourceLink(method.Url, "查阅依据") is { } source) body.Children.Add(source);
        var related = ReaderIndex.Resources.Where(r => method.Links.Contains("resource/" + r.Id)).ToList();
        if (related.Count > 0)
        {
            body.Children.Add(Line(21, 16));
            body.Children.Add(Print("相关资源与适用条件", 15, Muted, true));
        }
        foreach (var resource in related)
        {
            body.Children.Add(Headline(resource.Name, 22, 18, 4));
            body.Children.Add(Print(resource.Use, 16, after: 5));
            body.Children.Add(Print(resource.Avoid, 15, Muted, after: 3));
            if (SourceLink(resource.Url, "用法与示例") is { } usage) body.Children.Add(usage);
            if (SourceLink(resource.Terms, "许可与使用条件") is { } terms) body.Children.Add(terms);
            body.Children.Add(Print($"查阅于 {resource.Checked}。采用前请核对具体版本与分发条件。", 13, Muted, before: 5));
        }
        return page;
    }

    private async Task ShowDaily(DailyIssue issue, CancellationToken token)
    {
        Page.Content = Paper(out var body);
        ArticleOpening(body, "每日研究", issue.Date, issue.Title.Length == 0 ? issue.State : issue.Title);
        if (!issue.Verified || issue.State != "正文已核验")
            body.Children.Add(Print(issue.Verified ? issue.State : "本机还没有通过正文校验的这一版。", 15, Rubric, after: 9));
        if (!issue.Verified) return;
        var figures = new StackPanel();
        body.Children.Add(figures);
        Prose(body, issue.Body);
        foreach (var art in DailyArt.Read(researchData.ArtRoot, issue))
        {
            if (token.IsCancellationRequested) return;
            string assets = researchData.ArtRoot;
            var picture = await Task.Run(() => art.Load(assets, issue));
            if (token.IsCancellationRequested) return;
            if (picture?.Bitmap is not { } bitmap) continue;
            var button = Plate(bitmap, art.Caption, 360);
            figures.Children.Add(button);
            figures.Children.Add(Print(art.Caption, 14, Muted, before: 7, after: 4));
            if (SourceLink(art.Url, art.Source) is { } source) figures.Children.Add(source);
            figures.Children.Add(Line(10, 14));
        }
    }

    private Button Plate(BitmapSource source, string name, double height)
    {
        var image = new Image { Source = source, Stretch = Stretch.Uniform, MaxHeight = height };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var button = new Button
        {
            Content = image, Style = (Style)FindResource("QuietButton"), Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch, Background = Mat, ToolTip = "放大查看"
        };
        AutomationProperties.SetName(button, "放大查看 " + name);
        button.Click += (_, _) => Enlarge(button, source, name);
        return button;
    }

    private void Enlarge(Button opener, BitmapSource source, string name)
    {
        var panel = new DockPanel { Background = LocalMedia.Solid("#111D2B") };
        var bar = new DockPanel { Margin = new Thickness(18, 9, 18, 9) };
        var close = ActionButton("←  返回", () => Back());
        close.Background = Mat;
        const string zoomLabel = "放大至 2 倍";
        var toggle = ActionButton(zoomLabel, () => { });
        toggle.Background = Mat;
        DockPanel.SetDock(toggle, Dock.Right);
        bar.Children.Add(toggle);
        bar.Children.Add(close);
        bar.Children.Add(new TextBlock
        {
            Text = name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brushes.White, FontSize = 15, Margin = new Thickness(18, 0, 12, 0)
        });
        DockPanel.SetDock(bar, Dock.Top);
        panel.Children.Add(bar);
        var image = new Image { Source = source, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        var view = new ScrollViewer
        {
            Content = image, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(20, 0, 20, 20)
        };
        bool magnified = false;
        void Fit()
        {
            if (!magnified)
            {
                image.Width = image.Height = double.NaN;
                return;
            }
            double scale = 2 * Math.Min(view.ActualWidth / source.Width, view.ActualHeight / source.Height);
            image.Width = scale * source.Width;
            image.Height = scale * source.Height;
        }
        view.SizeChanged += (_, _) => Fit();
        toggle.Click += (_, _) =>
        {
            magnified = !magnified;
            view.HorizontalScrollBarVisibility = view.VerticalScrollBarVisibility =
                magnified ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            Fit();
            view.UpdateLayout();
            view.ScrollToHorizontalOffset(view.ScrollableWidth / 2);
            view.ScrollToVerticalOffset(view.ScrollableHeight / 2);
            toggle.Content = magnified ? "适应窗口" : zoomLabel;
            AutomationProperties.SetName(toggle, toggle.Content.ToString());
        };
        panel.Children.Add(view);
        Spread.Visibility = Visibility.Hidden;
        FullPage.Content = panel;
        FullPage.Visibility = Visibility.Visible;
        dismiss = () =>
        {
            FullPage.Content = null;
            FullPage.Visibility = Visibility.Collapsed;
            Spread.Visibility = Visibility.Visible;
            dismiss = null;
            opener.Focus();
            opener.BringIntoView();
        };
        close.Focus();
    }
}
