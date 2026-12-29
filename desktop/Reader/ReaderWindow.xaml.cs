using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DesignAtlas;

internal partial class ReaderWindow : Window
{
    [STAThread]
    public static int Main(string[] args)
    {
        var app = new Application();
#if DEBUG
        if (args is ["--check-reader", _] or ["--check-reader", _, "--live"])
            return Check(app, args[1], args.Length == 3);
#endif
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DesignAtlas.Reader", "WebView2");
        return app.Run(new ReaderWindow(ReaderIndex.ResearchRoot(AppContext.BaseDirectory), folder,
            EagleLibrary.LoadAsync));
    }

    private readonly string root, profile;
    private readonly Func<CancellationToken, Task<EagleLibrary>> loadEagle;
    private readonly CancellationTokenSource lifetime = new();
    private readonly SemaphoreSlim thumbnailSlots = new(3);
    private readonly Dictionary<Shelf, Position> history = [];
    private sealed record Position(string Id, string Search, string Folder, double Offset = 0);
    private sealed record Source(Shelf Shelf, Position Position, string Label, string Trigger, string Title);
    private readonly Stack<Source> trail = new();
    private readonly Dictionary<string, Button> studyLinks = [];
    private Shelf shelf = Shelf.Topics;
    private LocalLibrary researchData;
    private List<StudyReport> reports = [];
    private int unreadReports;
    private EagleLibrary? eagle;
    private ReadingEntry[] entries = [];
    private bool changing, refreshing, openingEagle, closed;
    private ReadingEntry? displayed;
    private CancellationTokenSource? render;
    private StudyPreview? example;
    private Action? dismiss;
    private string shelfMessage = "";
    private Task pending = Task.CompletedTask;

    private ReaderWindow(string root, string profile, Func<CancellationToken, Task<EagleLibrary>> load)
    {
        this.root = root;
        this.profile = profile;
        loadEagle = load;
        researchData = new LocalLibrary(root);
        InitializeComponent();
        if (Icon is BitmapFrame { Decoder: IconBitmapDecoder icons })
            TitleMark.Source = icons.Frames.OrderByDescending(frame => frame.PixelWidth).First();
        var screen = SystemParameters.WorkArea;
        Width = Math.Min(Width, screen.Width * .93);
        Height = Math.Min(Height, screen.Height * .92);
        SizeChanged += (_, _) => RailWidth.Width = new GridLength(ActualWidth switch
            { < 1070 => 254, < 1240 => 274, _ => 296 });
        Index.SizeChanged += (_, args) =>
        {
            if (args.HeightChanged && args.NewSize.Height < args.PreviousSize.Height &&
                Index.SelectedItem is ReadingEntry selected) Index.ScrollIntoView(selected);
        };
        Loaded += (_, _) => pending = ReloadResearch(true);
        Closed += (_, _) =>
        {
            closed = true;
            lifetime.Cancel();
            StopDisplay();
            lifetime.Dispose();
        };
    }

    private void WindowChanged(object sender, EventArgs e)
    {
        if (Frame == null) return;
        bool max = WindowState == WindowState.Maximized;
        Frame.Margin = max ? new Thickness(SystemParameters.WindowResizeBorderThickness.Left + 4) : new Thickness();
        MaximizeButton.Content = max ? "\uE923" : "\uE922";
        string name = max ? "还原" : "最大化";
        MaximizeButton.ToolTip = name;
        AutomationProperties.SetName(MaximizeButton, name);
    }

    private void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void CloseReader(object sender, RoutedEventArgs e) => Close();

    private async Task ReloadResearch(bool initial)
    {
        if (refreshing) return;
        var requestedShelf = shelf;
        var requestedEntry = displayed;
        refreshing = true;
        if (initial)
        {
            Page.Content = Empty("正在读取本机研究…");
            Status.Text = "正在打开索引";
        }
        Refresh.IsEnabled = false;
        try
        {
            (researchData, reports, unreadReports) = await Task.Run(() => ReaderIndex.LoadResearch(root));
            if (closed || shelf == Shelf.Eagle) return;
            // An older refresh may finish after a new document has already opened.
            // Keep the new page alive, and use the updated collection on its next visit.
            if (!initial && (requestedShelf != shelf || !ReferenceEquals(requestedEntry, displayed))) return;
            if (initial && shelf == Shelf.Topics && researchData.Works.Count == 0)
                shelf = researchData.Issues.Any(i => i.Verified) ? Shelf.Daily : Shelf.Studies;
            SelectShelf(shelf, Current(), keepExample: initial);
        }
        catch (Exception e) when (LocalMedia.Recoverable(e) || e is InvalidOperationException)
        {
            if (closed || shelf == Shelf.Eagle || requestedShelf != shelf || !ReferenceEquals(requestedEntry, displayed)) return;
            SelectShelf(initial ? Shelf.Studies : shelf);
            Status.Text = "研究资料暂时无法读取。可按 F5 重试。";
        }
        finally { refreshing = false; Refresh.IsEnabled = true; }
    }

    private async Task ReloadEagle()
    {
        if (openingEagle) return;
        openingEagle = true;
        var token = lifetime.Token;
        try
        {
            if (shelf == Shelf.Eagle)
            {
                Status.Text = "正在读取 Eagle 索引…";
                if (eagle == null) Page.Content = Empty("正在读取 Eagle 里的 Design Atlas…");
            }
            eagle = await loadEagle(token);
            if (!closed && shelf == Shelf.Eagle) SelectShelf(shelf, Current());
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) when (LocalMedia.Recoverable(e) || e is InvalidOperationException)
        {
            eagle = null;
            if (!closed && shelf == Shelf.Eagle)
            {
                SelectShelf(shelf);
                Status.Text = "暂时无法读取 Eagle。可按 F5 重试。";
            }
        }
        finally { openingEagle = false; }
    }

    private void RefreshPage(object sender, RoutedEventArgs e)
    {
        if (closed || (shelf == Shelf.Eagle ? openingEagle : refreshing)) return;
        pending = shelf == Shelf.Eagle ? ReloadEagle() : ReloadResearch(false);
    }

    private static string Label(Shelf value) => value switch
    {
        Shelf.Topics => "专题图录", Shelf.Daily => "每日研究", Shelf.Studies => "阶段成果", _ => "Eagle 素材"
    };

    private void Mark(Button button, bool active)
    {
        button.Tag = active ? "selected" : null;
        AutomationProperties.SetItemStatus(button, active ? "当前" : "");
    }

    private void Highlight()
    {
        Mark(TopicTab, shelf == Shelf.Topics);
        Mark(DailyTab, shelf == Shelf.Daily);
        Mark(StudyTab, shelf == Shelf.Studies);
        Mark(EagleTab, shelf == Shelf.Eagle);
    }

    private Position Current() => new((Index.SelectedItem as ReadingEntry)?.Id ?? "",
        Query.Text, Folders.SelectedIndex > 0 ? (Folders.SelectedItem as string ?? "") : "",
        (Page.Content as ScrollViewer)?.VerticalOffset ?? 0);

    private void Remember()
    {
        history[shelf] = Current();
    }

    private void Switch(Shelf target)
    {
        if (shelf == target && trail.Count == 0)
        {
            if (dismiss != null) Back();
            return;
        }
        trail.Clear();
        Remember();
        SelectShelf(target);
    }

    private void ShowTopics(object sender, RoutedEventArgs e) => Switch(Shelf.Topics);
    private void ShowIssues(object sender, RoutedEventArgs e) => Switch(Shelf.Daily);
    private void ShowStudies(object sender, RoutedEventArgs e) => Switch(Shelf.Studies);
    private void ShowLibrary(object sender, RoutedEventArgs e) => Switch(Shelf.Eagle);

    private void SelectShelf(Shelf target, Position? where = null, bool keepExample = false)
    {
        if (closed) return;
        var running = keepExample && target == Shelf.Studies && displayed?.Content is StudyExample &&
            displayed.Id == where?.Id ? displayed : null;
        if (running == null) StopDisplay();
        changing = true;
        try
        {
            shelf = target;
            Highlight();
            where ??= history.GetValueOrDefault(shelf);
            Query.Text = where?.Search ?? "";
            Hint.Text = target switch
            {
                Shelf.Topics => "搜索专题、作者或作品",
                Shelf.Daily => "搜索日期或正文",
                Shelf.Studies => "搜文章、案例、组件或动效",
                _ => "搜名称或标签，如动效"
            };
            entries = ReaderIndex.Entries(shelf, researchData, eagle, reports)
                .Select(item => item.Id == running?.Id ? running : item).ToArray();
            Folders.Visibility = target == Shelf.Eagle && entries.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            Folders.ItemsSource = target == Shelf.Eagle
                ? new[] { "全部文件夹" }.Concat(eagle?.Items.Select(i => i.Folder).Distinct().Order().AsEnumerable() ?? []).ToArray()
                : null;
            if (where?.Folder.Length > 0 && Folders.Items.Contains(where.Folder)) Folders.SelectedItem = where.Folder;
            else if (target == Shelf.Eagle) Folders.SelectedIndex = 0;
            shelfMessage = target switch
            {
                Shelf.Eagle => eagle?.Status ?? "Eagle",
                Shelf.Daily when researchData.DailyError || researchData.Issues.Any(i => !i.Verified) => "仅列出正文已核验的日稿",
                Shelf.Topics when researchData.Skipped + researchData.TopicErrors > 0 =>
                    $"跳过 {researchData.Skipped + researchData.TopicErrors} 条异常资料",
                Shelf.Studies => unreadReports > 0 ? $"跳过 {unreadReports} 份异常资料" : "阶段成果",
                _ => Label(target)
            };
            ReturnBar.Visibility = trail.Count != 0 ? Visibility.Visible : Visibility.Collapsed;
            if (trail.TryPeek(out var back))
            {
                ReturnButton.Content = "←  返回" + back.Label;
                ReturnTitle.Text = back.Title;
            }
        }
        finally { changing = false; }
        Filter(where?.Id, restoring: true);
        if (where is { Offset: > 0 } && displayed?.Id == where.Id)
            pending = RestoreOffset(pending, displayed, where.Offset);
        if (target == Shelf.Eagle && eagle == null && !openingEagle) pending = ReloadEagle();
    }

    private async Task RestoreOffset(Task loaded, ReadingEntry item, double offset)
    {
        await loaded;
        await Dispatcher.Yield(DispatcherPriority.Loaded);
        if (!closed && ReferenceEquals(displayed, item) && Page.Content is ScrollViewer reader)
            reader.ScrollToVerticalOffset(offset);
    }

    private void Filter(string? id, bool restoring = false)
    {
        var terms = Query.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        ClearQuery.Visibility = Query.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Hint.Visibility = Query.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        string? folder = shelf == Shelf.Eagle && Folders.SelectedIndex > 0 ? Folders.SelectedItem as string : null;
        var visible = entries.Where(x => (folder == null || x.Content is EagleItem item && item.Folder == folder)
            && x.Matches(terms)).ToArray();
        var selected = visible.FirstOrDefault(x => x.Id == id);
        bool missing = restoring && !string.IsNullOrEmpty(id) && selected == null && entries.Length > 0;
        if (!missing) selected ??= visible.FirstOrDefault();
        changing = true;
        try
        {
            Index.ItemsSource = visible;
            Index.SelectedItem = selected;
            if (selected != null) Index.ScrollIntoView(selected);
        }
        finally { changing = false; }
        Status.Text = shelfMessage + "   ·   " + (visible.Length < entries.Length
            ? $"{visible.Length} / {entries.Length}" : $"{visible.Length} 条");
        if (selected != null)
        {
            if (!ReferenceEquals(selected, displayed)) Display(selected, restoring && id == selected.Id);
            else if (!restoring && materialPicker != null && terms.Length > 0)
                materialPicker.SelectedItem = MaterialSheet.For(Query.Text, currentMaterial);
            else if (!restoring && selected.Content is Topic topic && terms.Length > 0)
            {
                int current = topic.Works.FindIndex(w => w.Id == plates.GetValueOrDefault(topic.Code));
                int match = ReaderIndex.PlateFor(topic, terms, current);
                if (current >= 0 && match != current)
                {
                    turnPage?.Invoke(match - current);
                    if (Page.Content is ScrollViewer article) article.ScrollToTop();
                }
            }
        }
        else
        {
            StopDisplay();
            Page.Content = Empty(missing ? "刚才的条目已不在当前范围。请从左侧重新选择。" : entries.Length == 0 ? shelf switch
            {
                Shelf.Eagle => eagle?.Status ?? "尚未读取 Eagle",
                Shelf.Daily => "本机暂无日稿，可以先看看阶段成果。",
                _ => "本机暂无这一栏资料，可以先看看阶段成果。"
            } : "这里没有匹配项。可以换个词，或调整文件夹。");
            if (missing) Query.Focus();
        }
    }

    private void SearchChanged(object sender, TextChangedEventArgs e)
    {
        if (!changing && IsLoaded) Filter(Current().Id);
    }
    private void ClearSearch(object sender, RoutedEventArgs e) { Query.Clear(); Query.Focus(); }
    private void FolderChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!changing && shelf == Shelf.Eagle) Filter(Current().Id);
    }

    private void Selected(object sender, SelectionChangedEventArgs e)
    {
        if (!changing && Index.SelectedItem is ReadingEntry item && !ReferenceEquals(displayed, item)) Display(item);
    }

    private Button StudyLink(StudyExample study)
    {
        string id = "study/" + study.Id;
        string trigger = id;
        for (int occurrence = 2; studyLinks.ContainsKey(trigger); occurrence++)
            trigger = id + "#" + occurrence;
        var link = ActionButton(study.Name + "  →", () =>
        {
            Remember();
            trail.Push(new Source(shelf, Current(), displayed?.Content is DesignPattern ? "组合方法" : "原文",
                trigger, displayed?.Title ?? ""));
            SelectShelf(Shelf.Studies, new Position(id, "", ""));
            ReturnButton.Focus();
        });
        AutomationProperties.SetAutomationId(link, trigger);
        studyLinks.Add(trigger, link);
        return link;
    }

    private void Return(object sender, RoutedEventArgs e) => Back();

    private bool Back()
    {
        if (dismiss != null) { dismiss(); return true; }
        if (!trail.TryPop(out var back)) return false;
        Remember();
        SelectShelf(back.Shelf, back.Position);
        pending = FocusSource(pending, back, displayed);
        return true;
    }

    private async Task FocusSource(Task loaded, Source origin, ReadingEntry? entry)
    {
        await loaded;
        await Dispatcher.Yield(DispatcherPriority.Loaded);
        if (closed || !ReferenceEquals(displayed, entry)) return;
        if (entry?.Id == origin.Position.Id && studyLinks.TryGetValue(origin.Trigger, out var opener))
        {
            opener.Focus();
            opener.BringIntoView();
        }
        else FocusEntry();
    }

    private void FocusEntry()
    {
        if (Index.SelectedItem == null) { Query.Focus(); return; }
        Index.ScrollIntoView(Index.SelectedItem);
        Index.UpdateLayout();
        if (Index.ItemContainerGenerator.ContainerFromItem(Index.SelectedItem) is ListBoxItem item)
            item.Focus();
        else Index.Focus();
    }

    private void StopDisplay()
    {
        displayed = null;
        studyLinks.Clear();
        turnPage = null;
        materialPicker = null;
        showingEagleSample = false;
        if (Spread.Visibility == Visibility.Hidden) Spread.Visibility = Visibility.Visible;
        dismiss = null;
        render?.Cancel();
        render?.Dispose();
        render = null;
        example?.Dispose();
        example = null;
        if (FullPage.Content != null) FullPage.Content = null;
        FullPage.Visibility = Visibility.Collapsed;
        Page.Content = null;
    }

    private void Keys(object sender, KeyEventArgs e)
    {
        if (e.Handled || Folders.IsDropDownOpen || materialPicker?.IsDropDownOpen == true) return;
        if (dismiss != null && e.Key == Key.Escape && !(showingEagleSample && Query.IsKeyboardFocusWithin && Query.Text.Length > 0))
            Back();
        else if (dismiss != null && !showingEagleSample) return;
        else if (e.Key == Key.Escape && Query.IsKeyboardFocusWithin && Query.Text.Length > 0)
            Query.Clear();
        else if (e.Key == Key.Escape || (e.SystemKey == Key.Left && Keyboard.Modifiers == ModifierKeys.Alt))
        {
            if (!Back()) FocusEntry();
        }
        else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        { Query.Focus(); Query.SelectAll(); }
        else if (e.Key == Key.F5) RefreshPage(sender, e);
        else if (e.Key == Key.Enter && Query.IsKeyboardFocusWithin) FocusEntry();
        else return;
        e.Handled = true;
    }

    private void ChangeThumbnail(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is Image { IsLoaded: true } image) LoadThumbnail(image, null);
    }

    private void UnloadThumbnail(object sender, RoutedEventArgs? e)
    {
        var image = (Image)sender;
        if (image.Tag is CancellationTokenSource previous)
        { previous.Cancel(); previous.Dispose(); image.Tag = null; }
        image.Source = null;
    }

    private async void LoadThumbnail(object sender, RoutedEventArgs? e)
    {
        var image = (Image)sender;
        UnloadThumbnail(image, e);
        if (closed || image.DataContext is not ReadingEntry { Thumbnail: { } item }) return;
        var owner = eagle;
        var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        var token = request.Token;
        image.Tag = request;
        try
        {
            await thumbnailSlots.WaitAsync(token);
            try
            {
                var result = item switch
                {
                    EagleItem original when owner != null => (await owner.PreviewAsync(original, 152, true, token)).Image,
                    Study work => await Task.Run(() => work.Photo(152)?.Bitmap, token),
                    _ => null
                };
                if (!token.IsCancellationRequested && image.Tag == request) image.Source = result;
            }
            finally { thumbnailSlots.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error) when (LocalMedia.Recoverable(error)) { }
    }
}
