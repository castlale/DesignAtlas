using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesignAtlas;

internal partial class ReaderWindow
{
    private readonly Dictionary<string, string> plates = [];
    private Action<int>? turnPage;

    private async Task ShowTopic(Topic topic, CancellationToken token, bool resume)
    {
        var page = Paper(out var body, 1170, 32);
        Page.Content = page;
        var mast = new DockPanel();
        var counter = Print("", 15, Accent, true);
        counter.VerticalAlignment = VerticalAlignment.Center;
        counter.Margin = new Thickness(9, 0, 9, 0);
        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        BitmapSource? currentImage = null;
        string currentName = "";
        var zoom = ActionButton("放大图版", () => { });
        zoom.IsEnabled = false;
        zoom.Click += (_, _) =>
        {
            if (currentImage != null) Enlarge(zoom, currentImage, currentName);
        };
        controls.Children.Add(zoom);
        var previous = ActionButton("←", () => turnPage?.Invoke(-1), "上一件作品");
        var next = ActionButton("→", () => turnPage?.Invoke(1), "下一件作品");
        previous.ToolTip = "上一件作品";
        next.ToolTip = "下一件作品";
        previous.FontSize = next.FontSize = 21;
        previous.Padding = next.Padding = new Thickness(8, 2, 8, 4);
        var navigation = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 11) };
        navigation.Children.Add(previous);
        navigation.Children.Add(counter);
        navigation.Children.Add(next);
        DockPanel.SetDock(controls, Dock.Right);
        mast.Children.Add(controls);
        var issue = Print(topic.Code, 30, Rubric);
        issue.FontFamily = BookFace;
        var number = new Border
        {
            Child = issue, BorderBrush = Rule, BorderThickness = new Thickness(0, 0, 1, 0),
            VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(0, 0, 18, 0), Margin = new Thickness(0, 0, 18, 0)
        };
        DockPanel.SetDock(number, Dock.Left);
        mast.Children.Add(number);
        var title = Headline(topic.Title, 38, 0, 1);
        title.VerticalAlignment = VerticalAlignment.Center;
        mast.Children.Add(title);
        body.Children.Add(mast);
        var summary = Print(topic.Summary, 17, Muted, before: 9);
        if (topic.Summary.Length != 0) body.Children.Add(summary);
        var divider = Line(15, 21);
        body.Children.Add(divider);

        var hero = new Grid();
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.32, GridUnitType.Star) });
        hero.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var image = new Grid { Background = Mat, VerticalAlignment = VerticalAlignment.Top };
        hero.Children.Add(image);
        var notes = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var caption = new StackPanel();
        notes.Children.Add(navigation);
        notes.Children.Add(caption);
        Grid.SetColumn(notes, 1);
        hero.Children.Add(notes);
        body.Children.Add(hero);
        var strip = new UniformGrid { Rows = 1, Margin = new Thickness(-3, 15, -3, 7) };
        body.Children.Add(strip);

        if (topic.Article.Length > 0)
        {
            var article = new StackPanel { MaxWidth = 766 };
            article.Children.Add(Line(21, 20));
            string heading = topic.Article.Split('\n', 2)[0];
            int separator = heading.IndexOf('｜');
            article.Children.Add(Headline(separator != -1 ? heading[(separator + 1)..].Trim() : "专题长文", 27));
            Prose(article, topic.Article, true);
            body.Children.Add(article);
            var read = ActionButton("读专题长文  ↓", () =>
            {
                var point = article.TranslatePoint(default, body);
                page.ScrollToVerticalOffset(point.Y + body.Margin.Top);
                article.Focusable = true;
                article.Focus();
            });
            read.Margin = new Thickness(5, 0, 0, 0);
            controls.Children.Insert(1, read);
            article.Children.Add(ActionButton("回到图版  ↑", () => { page.ScrollToTop(); read.Focus(); }));
        }

        var tiles = new List<Border>();
        var thumbnails = new List<Image>();
        int remembered = topic.Works.FindIndex(w => w.Id == plates.GetValueOrDefault(topic.Code));
        int current = resume && remembered >= 0 ? remembered :
            ReaderIndex.PlateFor(topic, Query.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries), remembered);
        Task draw = Task.CompletedTask;
        int serial = 0;

        void Resize()
        {
            bool tight = page.ActualHeight < 690, narrow = page.ActualWidth < 770;
            body.Margin = tight ? new Thickness(24, 15, 24, 44) : new Thickness(36, 30, 36, 70);
            title.FontSize = tight || narrow ? 30 : 37;
            title.LineHeight = issue.LineHeight = tight || narrow ? 42 : 52;
            issue.FontSize = tight || narrow ? 24 : 30;
            summary.Margin = new Thickness(0, tight ? 4 : 9, 0, 0);
            divider.Margin = tight ? new Thickness(0, 10, 0, 13) : new Thickness(0, 20, 0, 23);
            strip.Margin = new Thickness(-3, tight ? 9 : 16, -3, 7);
            hero.ColumnDefinitions[0].Width = new GridLength(narrow ? 1.05 : 1.39, GridUnitType.Star);
            notes.Margin = new Thickness(narrow ? 21 : 35, 0, 4, 0);
            navigation.Margin = new Thickness(-7, 0, 0, tight ? 2 : 14);
            image.Height = Math.Clamp(page.ActualHeight - (tight ? 191 : 267), 274, 620);
            strip.Height = Math.Clamp(page.ActualWidth / Math.Max(1, topic.Works.Count) * .85, 45, 78);
        }
        page.SizeChanged += (_, _) => Resize();
        Resize();

        async Task Draw(int index)
        {
            if (token.IsCancellationRequested || index < 0 || index >= topic.Works.Count) return;
            int revision = ++serial;
            current = index;
            var work = topic.Works[index];
            plates[topic.Code] = work.Id;
            previous.IsEnabled = current > 0;
            next.IsEnabled = current + 1 < topic.Works.Count;
            counter.Text = $"{current + 1:00}   /   {topic.Works.Count:00}";
            AutomationProperties.SetLiveSetting(counter, AutomationLiveSetting.Polite);
            for (int i = 0; i < tiles.Count; i++)
            {
                tiles[i].BorderBrush = i == current ? Rubric : Brushes.Transparent;
                AutomationProperties.SetItemStatus(tiles[i], i == current ? "在读" : "");
            }
            image.Children.Clear();
            currentImage = null;
            zoom.IsEnabled = false;
            image.Children.Add(Empty("正在读取图版…"));
            caption.Children.Clear();
            caption.Children.Add(Print(work.Author + "   /   " + work.Year, 13, Muted, true));
            caption.Children.Add(Headline(work.Name, 27, 5, 5));
            if (work.Title != work.Name && work.Title != topic.Title)
                caption.Children.Add(Print(work.Title, 16, Accent, true, after: 8));
            caption.Children.Add(Print(work.Note, 16));
            caption.Children.Add(Line(15, 10));
            caption.Children.Add(Print("观察练习", 14, Rubric, true, after: 3));
            caption.Children.Add(Print(work.Tip, 15, Ink, after: 7));
            if (SourceLink(work.Url) is { } source) caption.Children.Add(source);

            BitmapSource? bitmap;
            try { await thumbnailSlots.WaitAsync(token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            try
            {
                if (revision != serial || token.IsCancellationRequested) return;
                bitmap = await Task.Run(() => work.Photo(1960)?.Bitmap);
            }
            finally { thumbnailSlots.Release(); }
            if (token.IsCancellationRequested || revision != serial) return;
            currentImage = bitmap;
            currentName = work.Name;
            zoom.IsEnabled = bitmap != null;
            image.Children.Clear();
            image.Children.Add(bitmap == null ? Empty("本机图版缺失或已变化。可查阅原作出处。")
                : Plate(bitmap, work.Name, 850));
        }

        for (int i = 0; i < topic.Works.Count; i++)
        {
            int index = i;
            var work = topic.Works[i];
            var picture = new Image { Stretch = Stretch.UniformToFill };
            thumbnails.Add(picture);
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            var button = ActionButton("", () => pending = draw = Draw(index), $"{i + 1:00}  {work.Name}");
            button.ToolTip = work.Name;
            button.Padding = new Thickness(0);
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.Background = Mat;
            button.Content = picture;
            var tile = new Border
            {
                Margin = new Thickness(2, 0, 2, 0), Padding = new Thickness(2),
                BorderThickness = new Thickness(2), Child = button, ClipToBounds = true
            };
            tiles.Add(tile);
            strip.Children.Add(tile);
        }
        turnPage = delta => pending = draw = Draw(current + delta);
        await (draw = Draw(current));
        for (int i = 0; i < topic.Works.Count; i++)
        {
            if (token.IsCancellationRequested) return;
            var work = topic.Works[i];
            var bitmap = await Task.Run(() => work.Photo(172)?.Bitmap);
            if (token.IsCancellationRequested) return;
            if (bitmap != null) thumbnails[i].Source = bitmap;
            else ((Button)tiles[i].Child).Content = (i + 1).ToString("00");
        }
        await draw;
    }
}
