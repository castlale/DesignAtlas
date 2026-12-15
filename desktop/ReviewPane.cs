using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Path=System.IO.Path;

namespace DesignAtlas;

public partial class MainWindow
{
    private readonly DispatcherTimer inboxTimer=new(){Interval=TimeSpan.FromSeconds(2)};
    private string inboxPath="";
    private List<Round> inbox=[];
    private readonly HashSet<string> broken=[];
    private ReviewExchange? review;
    private TextBlock? receipt;
    private Button? confirmButton;
    private int first;
    private bool together=true;
    private int notesOffset;
    private Action? closeSource;
    private string markMode="keep";
#if DEBUG
    internal string? TestInbox {get;init;}
#endif

    private void LoadReviews(string root)
    {
        inboxPath=Path.Combine(root,"reviews");
#if DEBUG
        inboxPath=TestInbox??Path.Combine(store?.DirectoryPath??root,"debug-reviews");
#endif
        ReadInbox();
        inboxTimer.Tick+=(_,_)=>ReadInbox();
        inboxTimer.Start();
    }

    private void ReadInbox()
    {
        try
        {
            if(!Directory.Exists(inboxPath)) return;
            bool changed=false;
            foreach(var path in Directory.EnumerateDirectories(inboxPath))
            {
                var id=Path.GetFileName(path);
                if(!Guid.TryParseExact(id,"N",out _) || inbox.Any(r=>r.Id==id) || broken.Contains(id)) continue;
                string file=Path.Combine(path,"request.json");
                if(!File.Exists(file)) continue;
                try { inbox.Add(ReviewExchange.ReadRequest(file)); changed=true; }
                catch(Exception ex) when(WorkspaceStore.Recoverable(ex)) { broken.Add(id); }
            }
            if(changed)
            {
                inbox=inbox.OrderByDescending(r=>File.GetLastWriteTimeUtc(Path.Combine(inboxPath,r.Id,"request.json"))).ToList();
                ReviewLabel.Text="选稿 •";
                if(section=="选稿" && review==null) RenderSection();
                else if(section=="选稿" && review is {Edited:false, Revision:not null} &&
                        inbox.FirstOrDefault(r=>r.Parent==review.Round.Id && r.ParentRevision==review.Revision) is {} next)
                {
                    PickRound(next);
                    RenderSection();
                }
            }
            if(receipt!=null && review!=null)
            {
                var returned=inbox.Any(r=>r.Parent==review.Round.Id && r.ParentRevision==review.Revision);
                receipt.Text=returned && !review.Edited?"已回稿   /   切换轮次查看":
                    review.State()+(inbox[0].Id!=review.Round.Id?"    ·    有其他轮次":"");
                if(confirmButton!=null && review.Linked && !review.Edited && review.Revision!=null)
                {
                    bool retry=!returned && review.Retry;
                    confirmButton.Content=retry?"重试连接":"已确认";
                    confirmButton.IsEnabled=retry;
                }
            }
        }
        catch(Exception ex) when(WorkspaceStore.Recoverable(ex))
        { ReviewTab.ToolTip=ex.Message; }
    }

    private void PickRound(Round round)
    {
        review=new ReviewExchange(inboxPath,round);
        first=0;
        notesOffset=0;
        together=round.Variants.Length>1 && round.Variants.All(v=>v.Notes==null);
        ReviewLabel.Text="选稿";
    }

    private void History(Button source)
    {
        var menu=new ContextMenu {PlacementTarget=source,Placement=PlacementMode.Bottom};
        foreach(var round in inbox)
        {
            var row=new MenuItem{Header=round.Project+"  /  "+round.Edition};
            row.Click+=(_,_)=>{
                try {PickRound(round);RenderSection();}
                catch(Exception ex) when(WorkspaceStore.Recoverable(ex))
                { MessageBox.Show(this,ex.Message,"该轮预览无法打开"); }
            };
            menu.Items.Add(row);
        }
        menu.IsOpen=true;
    }

    private void StepReview(int delta)
    {
        if(review==null) return;
        int next=Math.Clamp(first+delta,0,review.Pictures.Length-(together?2:1));
        if(next==first) return;
        Transition(Math.Sign(delta));
        first=next;
        notesOffset=0;
        RenderSection();
        Reader.Focus();
    }

    private void WriteDecision(bool confirm=false)
    {
        if(review==null) return;
        try { review.Persist(confirm); }
        catch(Exception ex) when(WorkspaceStore.Recoverable(ex))
        { MessageBox.Show(this,"未写回，请重试。\n"+ex.Message,"选稿"); }
        RenderSection();
    }

    private FrameworkElement ReviewPage()
    {
        closeSource=null;
        var layout=new DockPanel{Background=Surface.Solid("#1D1E20"),LastChildFill=true};
        TextBlock Text(string s,double size,bool bold=false)
        {
            var t=Copy(s,size,Brushes.WhiteSmoke,bold);
            t.Margin=new Thickness(0);
            t.VerticalAlignment=VerticalAlignment.Center;
            t.TextWrapping=TextWrapping.NoWrap;
            t.TextTrimming=TextTrimming.CharacterEllipsis;
            return t;
        }
        var head=new DockPanel {Margin=new Thickness(23,12,16,12)};
        DockPanel.SetDock(head,Dock.Top);
        layout.Children.Add(head);
        if(inbox.Count==0)
        {
            var empty=new StackPanel {VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
            empty.Children.Add(Text("等待项目预览",28,true));
            empty.Children.Add(Text(broken.Count==0?"收到新稿后会在这里显示。":"有评审清单未通过校验。",16));
            layout.Children.Add(empty);
            return layout;
        }
        var history=Control("切换轮次  ▾");
        history.Click+=(_,_)=>History(history);
        DockPanel.SetDock(history,Dock.Right);head.Children.Add(history);
        try { if(review==null) PickRound(inbox[0]); }
        catch(Exception ex) when(WorkspaceStore.Recoverable(ex))
        {layout.Children.Add(Text("无法读取这轮图片。"+ex.Message,16));return layout;}
        var session=review!;
        var round=session.Round;
        int count=round.Variants.Length;
        receipt=Text(session.State(),13);
        receipt.ToolTip=session.ThreadId;
        receipt.Foreground=Surface.Solid("#F9AA92");
        receipt.Margin=new Thickness(5,0,20,0);
        DockPanel.SetDock(receipt,Dock.Right);head.Children.Add(receipt);
        head.Children.Add(Text(round.Project+"     /     "+round.Edition,18,true));

        var bottom=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(8,12,8,17)};
        DockPanel.SetDock(bottom,Dock.Bottom);layout.Children.Add(bottom);
        Button ButtonFor(string title,Action action,bool selected=false,bool enabled=true)
        {
            var b=Control(title,action,selected);
            if(!selected) b.Background=Surface.Solid("#37393D");
            b.IsEnabled=enabled;
            b.Padding=new Thickness(11,9,11,9);
            bottom.Children.Add(b);
            return b;
        }
        ButtonFor("←",()=>StepReview(-1),false,first>0);
        ButtonFor(together?"单张看":"并排看",()=>{
            Transition(0);
            if(together) first+=notesOffset;
            together=!together;
            if(together) first=Math.Min(first,count-2);
            notesOffset=0;
            RenderSection();
        },false,count>1);
        ButtonFor("→",()=>StepReview(1),false,first+(together?2:1)<count);
        ButtonFor("框选保留",()=>{markMode="keep";RenderSection();},markMode=="keep");
        ButtonFor("框选修改",()=>{markMode="change";RenderSection();},markMode=="change");
        ButtonFor("全部不用",()=>{
            for(int i=0;i<count;i++)session.Choices[i]=new Choice(session.Choices[i].Hash,"reject",[]);
            WriteDecision();
        });
        bool decided=session.Choices.Any(c=>c.Decision!="open" || c.Marks.Count>0);
        var submitted=session.Linked && !session.Edited && session.Revision!=null;
        confirmButton=ButtonFor(!session.Linked?"确认选择":!submitted?"确认并继续":session.Retry?"重试连接":"已确认",
            ()=>WriteDecision(true),true,decided && (!submitted || session.Retry));
        if(session.Linked) confirmButton.ToolTip="将本轮选稿与框选交给原 Codex 对话制作下一版，不发布。\n"+session.ThreadId;
        var host=new Grid();
        host.Children.Add(layout);
        if(round.Variants[first+notesOffset].Notes is {} notes)
        {
            var sidebar=ReviewSidebar(session,notes,host,layout);
            DockPanel.SetDock(sidebar,Dock.Right);
            layout.Children.Add(sidebar);
        }
        var grid=new UniformGrid{Rows=1,Columns=together?2:1,Margin=new Thickness(16,0,16,0)};
        layout.Children.Add(grid);
        for(int n=first;n<first+grid.Columns;n++)
        {
            int i=n;
            var pick=session.Choices[i];
            var panel=new DockPanel{Margin=new Thickness(6,0,6,0)};
            var bar=new DockPanel{Margin=new Thickness(0,12,0,0)};
            DockPanel.SetDock(bar,Dock.Bottom);panel.Children.Add(bar);
            void Option(string label,string value)
            {
                var b=Control(label,()=>{
                    string decision=pick.Decision==value?"open":value;
                    session.Choices[i]=pick with {Decision=decision,Marks=decision=="reject"?[]:pick.Marks};
                    WriteDecision();
                });
                b.Background=pick.Decision==value ? value=="keep"?Surface.Solid("#25634C"):Accent :Surface.Solid("#343638");
                b.Padding=new Thickness(12,7,12,7);
                b.Margin=new Thickness(6,0,0,0);
                DockPanel.SetDock(b,Dock.Right);
                bar.Children.Add(b);
            }
            Option(pick.Decision=="reject"?"已否决":"不用","reject");
            Option(pick.Decision=="keep"?"已选中":"选这版","keep");
            if(pick.Marks.Count>0)
            {
                var remove=Control("撤框",()=>{pick.Marks.RemoveAt(pick.Marks.Count-1);WriteDecision();});
                remove.Padding=new Thickness(6);
                DockPanel.SetDock(remove,Dock.Right);bar.Children.Add(remove);
            }
            var photo=session.Pictures[i];
            var image=Photo(photo);
            if(!together && round.Variants[i].Notes is { Compare:not null } notesForImage)
            {
                var toggle=Control(notesForImage.Label??"看对照图");
                toggle.Padding=new Thickness(9,7,9,7);
                toggle.Background=Surface.Solid("#343638");
                toggle.ToolTip="只临时切换对照图，选稿与框选仍以原稿为准";
                toggle.Click+=(_,_)=>{
                    if(image.Source!=photo.Bitmap)
                    {
                        image.Source=photo.Bitmap;
                        toggle.Content=notesForImage.Label??"看对照图";
                        return;
                    }
                    var alt=session.Evidence(notesForImage.Compare,2560);
                    if(alt==null || alt.PixelWidth!=photo.PixelWidth || alt.PixelHeight!=photo.PixelHeight)
                    {
                        toggle.IsEnabled=false;
                        toggle.Content="对照图不可用";
                        return;
                    }
                    image.Source=alt.Bitmap;
                    toggle.Content="恢复试排";
                };
                DockPanel.SetDock(toggle,Dock.Right);
                bar.Children.Add(toggle);
            }
            var name=Text($"{i+1:00} / {count:00}     {round.Variants[i].Title}",14);
            name.ToolTip=round.Variants[i].Notes==null?"此稿未附设计依据":round.Variants[i].Title;
            bar.Children.Add(name);
            var layer=new Canvas{Width=photo.PixelWidth,Height=photo.PixelHeight,Cursor=Cursors.Cross,
                Background=Brushes.White,ClipToBounds=true,ToolTip="在图上拖框标记。绿色保留，橙色修改。双击切换单张与并排。"};
            image.Width=layer.Width;image.Height=layer.Height;
            layer.Children.Add(image);
            AddMarks(layer,i);
            panel.Children.Add(new Viewbox{Stretch=Stretch.Uniform,Child=layer});
            grid.Children.Add(panel);
        }
        return host;
    }

    internal void RegionChosen(int index,string mode,Rect area)
    {
        var choice=review!.Choices[index];
        choice.Marks.Add(new Mark(mode,area.X,area.Y,area.Width,area.Height));
        if(choice.Decision=="reject") review.Choices[index]=choice with {Decision="open"};
        WriteDecision();
    }
    private void AddMarks(Canvas layer,int index)
    {
        var bounds=new Rect(0,0,layer.Width,layer.Height);
        Rectangle Outline(string kind)
        {
            var box=new Rectangle{Stroke=Surface.Solid(kind=="keep"?"#24E59C":"#FF684A"),
                Fill=Surface.Solid(kind=="keep"?"#2824E59C":"#28FF684A"),
                StrokeThickness=Math.Max(layer.Width,layer.Height)/205,IsHitTestVisible=false};
            layer.Children.Add(box);return box;
        }
        void Place(Rectangle shape,Rect area)
        {
            Canvas.SetLeft(shape,area.Left);Canvas.SetTop(shape,area.Top);
            shape.Width=area.Width;shape.Height=area.Height;
        }
        foreach(var mark in review!.Choices[index].Marks)
            Place(Outline(mark.Kind),Piece.Project(new Rect(mark.X,mark.Y,mark.W,mark.H),bounds));
        Point start=default;
        Rectangle? active=null;
        layer.MouseLeftButtonDown+=(_,e)=>{
            if(e.ClickCount==2 && review.Pictures.Length>1)
            {
                together=!together;
                first=together?Math.Min(index,review.Pictures.Length-2):index;
                notesOffset=index-first;
                Transition(0);RenderSection();return;
            }
            start=e.GetPosition(layer);active=Outline(markMode);layer.CaptureMouse();
        };
        layer.MouseMove+=(_,e)=>{
            if(active!=null) Place(active,Rect.Intersect(bounds,new Rect(start,e.GetPosition(layer))));
        };
        layer.LostMouseCapture+=(_,_)=>{if(active!=null)layer.Children.Remove(active);active=null;};
        layer.MouseLeftButtonUp+=(_,e)=>{
            if(active==null)return;
            var box=Rect.Intersect(bounds,new Rect(start,e.GetPosition(layer)));
            layer.ReleaseMouseCapture();
            if(box.Width>bounds.Width*.008 && box.Height>bounds.Height*.008)
                RegionChosen(index,markMode,Piece.Relative(box,bounds));
        };
    }
}
