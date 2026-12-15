using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesignAtlas;

public partial class MainWindow
{
    private LocalLibrary library = null!;
    private HashSet<string> favorites = [];
    private string section = "工作台", sectionTitle = "", origin = "图谱";
    private bool browsing => section!="工作台";
    private int current, category;
    private double shelfOffset;
    private static readonly Brush Charcoal=Surface.Solid("#202024"), Ivory=Surface.Solid("#F6F3EC");
    private static readonly Brush Accent=Surface.Solid("#B23824");
    private static readonly string[] Navigation=["灵感","图谱","收藏","复盘","审美","选稿","工作台"];
    internal void OpenLibrary()
    {
        Rail.SizeChanged+=(_,_)=>{
            foreach(Button btn in Pages.Children)
                btn.Padding=new Thickness(4,Rail.ActualHeight<650?4:7,4,Rail.ActualHeight<650?4:7);
        };
        string dir=Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..")));
#if DEBUG
        if(Directory.Exists(".local")) dir=Path.GetFullPath(".local");
#endif
        if(Path.GetFileName(dir)!=".local") dir=Path.Combine(AppContext.BaseDirectory,"library");
        library = new LocalLibrary(dir);
#if DEBUG
        if(TestInbox!=null) library=new LocalLibrary(dir){TopicRoot=Path.Combine(TestInbox,"..","topics")};
#endif
        library.Load();
        WatchDaily();
        LoadReviews(dir);
        GoToSection(inbox.Count>0?"选稿":library.Works.Count>0?"灵感":"工作台",false);
    }

    internal bool GoToSection(string next,bool animate=true)
    {
        if(!Navigation.Contains(next) || View.Viewing) return false;
        if(section==next && animate)
        {
            if(section=="图谱" && category==2) { category=0;RenderSection(); }
            return true;
        }
        if(animate) Transition(Math.Sign(Array.IndexOf(Navigation,next)-Array.IndexOf(Navigation,section)));
        double restore=section=="灵感" && next==origin?shelfOffset:0;
        if(section is "图谱" or "收藏" && next=="灵感")
        {
            origin=section;
            shelfOffset=(Reader.Content as ScrollViewer)?.VerticalOffset??0;
        }
        else if(next!="灵感") shelfOffset=0;
        section=next;
        foreach(Button btn in Pages.Children)
            btn.Background=Equals(btn.Tag,next)?Active:Brushes.Transparent;
        Reader.Visibility=browsing?Visibility.Visible:Visibility.Collapsed;
        Stage.Visibility=browsing?Visibility.Hidden:Visibility.Visible;
        if(browsing)
        {
            RenderSection();
            Reader.Focus();
            if(restore>0 && Reader.Content is ScrollViewer index)
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>index.ScrollToVerticalOffset(restore));
        }
        else
        {
            Reader.Content=null;
            View.Focus();
        }
        UpdateUi();
        return true;
    }
    private void ReturnToIndex() => GoToSection(origin);
    private bool LibraryKeys(KeyEventArgs e)
    {
        if(!browsing || e.Key==Key.F1) return false;
        if(section=="选稿" && closeSource!=null && e.Key is Key.Escape or Key.Left or Key.Right)
        {
            if(e.Key==Key.Escape) closeSource();
            e.Handled=true;
            return true;
        }
        if(section=="选稿" && e.Key is Key.Left or Key.Right)
        {
            StepReview(e.Key==Key.Right?1:-1);
            e.Handled=true;
            return true;
        }
        if(e.Key==Key.O && Keyboard.Modifiers==ModifierKeys.Control) { GoToSection("工作台");Command("add");e.Handled=true; }
        else if(e.Key==Key.Escape)
        {
            if(section=="灵感") ReturnToIndex();
            else if(section=="图谱" && category==2) { category=0;RenderSection(); }
            else GoToSection("灵感");
            e.Handled=true;
        }
        else if(section=="灵感" && e.Key is Key.Left or Key.Right && e.OriginalSource is not Slider)
        {
            Turn(e.Key==Key.Left?-1:1);
            e.Handled=true;
        }
        return true;
    }
    private void Turn(int step)
    {
        int target=current+step;
        if(target<0 || target>=library.Works.Count) return;
        int from=library.Works[current].Category, to=library.Works[target].Category;
        if(from!=to && (from>=3 || to>=3)) return;
        Transition(step);
        current=target;
        RenderSection();
        Reader.Focus();
    }
    private bool CheckTopics()
    {
        var id=library.Works.ElementAtOrDefault(current)?.Id;
        if(!library.ReloadTopics()) return false;
        current=Math.Max(0,library.Works.FindIndex(w=>w.Id==id));
        if(category>=3 && !library.Topics.ContainsKey(category)) category=0;
        return true;
    }
    private void BringToBoard(Picture picture,string name)
    {
        GoToSection("工作台");
        View.SetTool(Tool.Select);
        var placed=Board.Items.FirstOrDefault(p=>p.Image.File.Hash==picture.File.Hash && !p.Image.Missing && p.Source==Piece.Whole);
        if(placed==null)
        {
            double w=320, h=w*picture.PixelHeight/picture.PixelWidth;
            var beside=Board.Current?.Frame??new Rect(View.Camera.Center,new Size(1,1));
            var frame=Board.FreeSpace(beside,w,h);
            placed=new Piece(name,picture,frame);
            Board.Commit(Board.Items.Append(placed),[placed.Id]);
        }
        else Board.Select(placed.Id);
        View.Fit(true);
    }
    private void RenderSection()
    {
        if(section is "图谱" or "收藏") CheckTopics();
        sectionTitle=section;
        if(section=="选稿")
        {
            sectionTitle="工作台    /    选稿";
            Reader.Content=ReviewPage();
        }
        else if(section=="图谱" && category==2)
        {
            sectionTitle="图谱    /    每日研究";
            library.ReloadDaily();
            Reader.Content=DailyPage();
        }
        else if(section=="灵感" && library.Works.Count>0)
        {
            var work=library.Works[current];
            if(library.Topics.TryGetValue(work.Category,out var topic))
            {
                sectionTitle+="    /    "+topic.Title;
                Reader.Content=TopicStudy(work,topic);
            }
            else
            {
                sectionTitle+="    /    "+(work.Category==1?"孟菲斯":"瑞士国际主义");
                Reader.Content=Inspiration(work);
            }
        }
        else
        {
            var body=new StackPanel {Margin=new Thickness(54,38,54,55),MaxWidth=1290};
            if(section is "图谱" or "收藏") Shelf(body);
            else if(section=="复盘") Review(body);
            else if(section=="审美") Taste(body);
            else body.Children.Add(Copy("本机尚未载入专题，打开工作台添加自己的图片。",21));
            if(library.Skipped>0) body.Children.Add(Copy($"有 {library.Skipped} 份本机资料未通过读取或核验，已跳过。",14,Accent));
            Reader.Content=new ScrollViewer { Background=Ivory,Content=body,
                HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
        }
        Heading.Text=sectionTitle;
        QueueSave();
    }
    private static TextBlock Copy(string text,double size,Brush? brush=null,bool bold=false)
    {
        return new TextBlock {Text=text,FontSize=size,Foreground=brush??Charcoal,TextWrapping=TextWrapping.Wrap,
            FontWeight=bold?FontWeights.Bold:FontWeights.Normal,Margin=new Thickness(0,0,0,10)};
    }
    private static Button Control(string title,Action? click=null,bool selected=false)
    {
        var button=new Button {Content=title,Background=selected?Accent:Charcoal,
            Margin=new Thickness(0,0,9,0),Padding=new Thickness(16,10,16,10)};
        if(click!=null) button.Click+=(_,_)=>click();
        return button;
    }
    private static Image Photo(Picture source)
    {
        var image=new Image{Source=source.Bitmap,Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        return image;
    }
    private void Shelf(StackPanel body)
    {
        bool saved=section=="收藏";
        body.Children.Add(Copy(saved?"我的收藏":"设计图谱",38,null,true));
        if(!saved)
        {
            var filters=new WrapPanel { Margin=new Thickness(0,10,0,22) };
            void Filter(int tab,string name,int count)
            {
                var button=Control(name+"   "+count,()=>
                { Transition(Math.Sign(tab-category));category=tab;RenderSection(); },category==tab);
                button.Margin=new Thickness(0,0,9,8);
                filters.Children.Add(button);
            }
            Filter(0,"瑞士国际主义",library.Works.Count(w=>w.Category==0));
            Filter(1,"孟菲斯",library.Works.Count(w=>w.Category==1));
            Filter(2,"每日研究",library.Issues.Count);
            foreach(var (id,t) in library.Topics.OrderBy(kv=>kv.Key>=1000?kv.Key:-kv.Key))
                Filter(id,t.Code+"  "+t.Title,t.Works.Count);
            body.Children.Add(filters);
            if(library.TopicErrors>0) body.Children.Add(Copy($"有 {library.TopicErrors} 个专题未通过核验，已跳过更新。",14,Accent));
            if(library.Topics.TryGetValue(category,out var topic)) TopicHeader(body,topic);
        }
        var grid=new UniformGrid{Columns=!saved && library.Topics.TryGetValue(category,out var selected) && selected.Works.Count==3?3:4};
        for(int i=0;i<library.Works.Count;i++)
        {
            var item=library.Works[i];
            if(saved?!favorites.Contains(item.Id):item.Category!=category) continue;
            var group=new StackPanel();
            if(item.Photo(560) is Picture picture)
            {
                FrameworkElement img=library.Topics.TryGetValue(item.Category,out var issue)
                    ? StudyImage(picture,issue,item):Photo(picture);
                img.Height=item.Category==0?218:item.Category>=3?150:182;
                group.Children.Add(img);
            }
            else group.Children.Add(Copy("图例待补    /    查看笔记与出处",14,Accent));
            var title=Copy((item.Category>=3?$"{item.Number:00}   ":"")+item.Title,16,null,true);
            title.Margin=new Thickness(0,12,0,3);
            group.Children.Add(title);
            group.Children.Add(Copy(item.Name+"    "+item.Year,13,Brushes.DimGray));
            int index=i;
            var card=Control("",()=>{current=index;GoToSection("灵感");});
            card.Content=group;
            card.Background=Brushes.Transparent;
            card.Margin=new Thickness(0,0,12,18);
            card.Padding=new Thickness(10);
            card.ToolTip="查看「"+item.Title+"」";
            group.Background=Ivory;
            grid.Children.Add(card);
        }
        if(grid.Children.Count==0)
        {
            body.Children.Add(Copy(saved?"在灵感页点「收藏」，下次打开时就能在这里找到它。":"未找到本机专题图例。",17));
            body.Children.Add(Control("去看灵感",()=>GoToSection("灵感")));
        }
        else body.Children.Add(grid);
    }
    private void Review(StackPanel body)
    {
        body.Children.Add(Copy("项目复盘",36,null,true));
        if(library.Cover!=null)
        {
            var image=Photo(library.Cover);
            image.MaxHeight=360;
            image.HorizontalAlignment=HorizontalAlignment.Left;
            body.Children.Add(image);
        }
        var open=Control("继续在工作台对照",()=>GoToSection("工作台"),true);
        open.HorizontalAlignment=HorizontalAlignment.Left;
        open.Margin=new Thickness(0,20,0,20);
        body.Children.Add(open);
        var summary=Copy(library.Review.Length>0?library.Review:"本机暂无复盘摘要。",17);
        summary.LineHeight=30;
        body.Children.Add(summary);
    }
    private void Taste(StackPanel body)
    {
        body.Children.Add(Copy("审美记忆与反例",36,null,true));
        body.Children.Add(Copy("本机项目底稿   /   仅供回看，不自动应用到新项目。",16,Accent));
        foreach(var (title,bodyText) in library.Observations)
        {
            var header=Copy(title,21,null,true);
            header.Margin=new Thickness(0,22,0,8);
            body.Children.Add(header);
            var note=Copy(bodyText,16);
            note.LineHeight=29;
            body.Children.Add(note);
        }
        if(library.Observations.Count==0) body.Children.Add(Copy("本机还没有项目记录。",18));
    }
}
