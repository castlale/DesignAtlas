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
    private string modernInbox="";
    private List<Round> inbox=[];
    private readonly HashSet<string> broken=[];
    private ReviewExchange? review;
    private bool openedByUser;
    private TextBlock? receipt;
    private Button? confirmButton;
    private int first;
    private bool together=true;
    private int notesOffset;
    private Action? closeSource;
    private string markMode="keep";
#if DEBUG
    internal string? TestInbox {get;init;}
    internal string? TestModernInbox {get;init;}
    internal void InspectReview(string id)
    {
        ReadInbox();
        PickRound(inbox.Single(r=>r.Id==id),true);
        GoToSection("选稿",false);
    }
    internal ReviewExchange? CurrentReview=>review;
    internal int CurrentReviewIndex=>first;
    internal int ComparisonIndex=>together?RightIndex:-1;
    internal string? ComparisonId=>together?(comparison??review)?.Round.Id:null;
    internal void ScanReviewInbox()=>ReadInbox();
#endif

    private void LoadReviews(string root)
    {
        inboxPath=Path.Combine(root,"reviews");
        modernInbox=Path.Combine(root,"reviews-v2");
#if DEBUG
        inboxPath=TestInbox??Path.Combine(store?.DirectoryPath??root,"debug-reviews");
        modernInbox=TestModernInbox??(TestInbox!=null
            ?Path.GetFullPath(Path.Combine(TestInbox,"..","reviews-v2"))
            :Path.Combine(store?.DirectoryPath??root,"debug-reviews-v2"));
#endif
        ReadInbox();
        inboxTimer.Tick+=(_,_)=>ReadInbox();
        inboxTimer.Start();
    }

    private void ReadInbox()
    {
        try
        {
            bool changed=false;
            foreach(var directory in new[]{modernInbox,inboxPath})
            {
                if(!Directory.Exists(directory))continue;
                bool modern=directory==modernInbox;
                var known=inbox.Where(r=>(r.Protocol==2)==modern).Select(r=>r.Id).ToHashSet();
                foreach(var path in Directory.EnumerateDirectories(directory))
                {
                    var id=Path.GetFileName(path);
                    if(!Guid.TryParseExact(id,"N",out _) || known.Contains(id) || broken.Contains(path)) continue;
                    string file=Path.Combine(path,"request.json");
                    if(!File.Exists(file) || modern && !File.Exists(Path.Combine(path,"state.json")))continue;
                    try
                    {
                        var request=ReviewExchange.ReadRequest(file);
                        if(request.Protocol!=(modern?2:1))throw new InvalidDataException("选稿格式不匹配");
                        inbox.Add(request);
                        changed=true;
                    }
                    catch(InvalidDataException){broken.Add(path);}
                    catch(Exception ex) when(WorkspaceStore.Recoverable(ex)){ReviewTab.ToolTip=ex.Message;}
                }
            }
            if(changed)
            {
                inbox=inbox.OrderByDescending(r=>File.GetLastWriteTimeUtc(Path.Combine(FolderOf(r),"request.json"))).ToList();
                ReviewLabel.Text="选稿 •";
                if(section=="选稿" && review==null) RenderSection();
                else if(FreeToRefresh() && section=="选稿" && review is {Modern:false,Edited:false, Revision:not null} &&
                        inbox.FirstOrDefault(r=>r.Protocol==1 && r.Parent==review.Round.Id && r.ParentRevision==review.Revision) is {} next)
                {
                    PickRound(next);
                    RenderSection();
                }
            }
            if(receipt!=null && review!=null && section=="选稿")
            {
                if(review.Modern)
                {
                    if(FreeToRefresh() && review.RefreshState())RenderSection();
                    else RefreshModernActions(review);
                    return;
                }
                var returned=inbox.Any(r=>r.Protocol==1 && r.Parent==review.Round.Id && r.ParentRevision==review.Revision);
                receipt.Text=saveFailed?"未能保存，重试后再离开":returned && !review.Edited?"已回稿   /   切换轮次查看":
                    review.State()+(inbox[0].Id!=review.Round.Id?"    ·    有其他轮次":"");
                if(confirmButton!=null && review.Linked && !review.Edited && review.Revision!=null)
                {
                    bool retry=!returned && review.Retry;
                    confirmButton.Content=retry?"重试连接":"已确认";
                    confirmButton.IsEnabled=activeVoice==null && retry;
                }
            }
        }
        catch(Exception ex) when(WorkspaceStore.Recoverable(ex))
        { ReviewTab.ToolTip=ex.Message; }
    }

    private bool FreeToRefresh()=>activeVoice==null && closeSource==null && !saveFailed &&
        Mouse.Captured==null && Keyboard.FocusedElement is not TextBox;
    private string FolderOf(Round round)=>Path.Combine(round.Protocol==2?modernInbox:inboxPath,round.Id);

    private void PickRound(Round round,bool explicitView=false)
    {
        var session=new ReviewExchange(round.Protocol==2?modernInbox:inboxPath,round);
        review=session;
        openedByUser=false;
        if(explicitView)NoteReviewVisit(session);
        saveFailed=false;focusMark=null;feedbackClosed=false;
        first=0;
        notesOffset=0;
        comparison=null;rightPreview=0;pageFocus=null;
        together=!session.Modern && round.Variants.Length>1 && round.Variants.All(v=>v.Notes==null);
        ReviewLabel.Text="选稿";
    }

    // A restored preview only counts as seen on a deliberate interaction with this draft.
    private void NoteReviewVisit(ReviewExchange session)
    {
        if(review!=session || openedByUser)return;
        try {session.MarkOpened();openedByUser=true;}
        catch(Exception ex) when(WorkspaceStore.Recoverable(ex)){ReviewTab.ToolTip=ex.Message;}
    }

    private void StepReview(int delta)
    {
        if(review==null || activeVoice!=null || saveFailed) return;
        int next=Math.Clamp(first+delta,0,review.Pictures.Length-(together && !review.Modern?2:1));
        if(next==first) return;
        NoteReviewVisit(review);
        Transition(Math.Sign(delta));
        if(review.Modern && together && comparison==null && next==rightPreview)rightPreview=first;
        first=next;
        pageFocus=null;
        notesOffset=0;
        RenderSection();
        Reader.Focus();
    }

    private void WriteDecision(bool confirm=false)
    {
        if(review==null || activeVoice!=null) return;
        NoteReviewVisit(review);
        try { review.Persist(confirm);saveFailed=false; }
        catch(Exception ex) when(WorkspaceStore.Recoverable(ex) || ex is InvalidOperationException)
        {
            if(!confirm)saveFailed=true;
            MessageBox.Show(this,"未完成操作。\n"+ex.Message,"选稿");
        }
        RenderSection();
    }

    private FrameworkElement ReviewPage()
    {
        closeSource=null;
        modernActions.Clear();
        retryAction=null;withdrawAction=null;resultAction=null;feedbackHint=null;confirmButton=null;receipt=null;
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
        var history=Control(inbox.Any(r=>r.Protocol==2)?"选稿列表  ▾":"切换轮次  ▾");
        history.Click+=(_,_)=>History(history);
        DockPanel.SetDock(history,Dock.Right);head.Children.Add(history);
        try
        {
            if(review==null)PickRound(FirstReview());
            else if(review.Modern && FreeToRefresh())review.RefreshState();
        }
        catch(Exception ex) when(WorkspaceStore.Recoverable(ex))
        {layout.Children.Add(Text("无法读取这轮图片。"+ex.Message,16));return layout;}
        var session=review!;
        var round=session.Round;
        int count=round.Variants.Length;
        if(session.Modern)
        {
            resultAction=Control("看新稿",()=>{
                if(LinkedResult(session) is {} child)OpenRound(child);
            });
            resultAction.Foreground=ReviewPeach;
            DockPanel.SetDock(resultAction,Dock.Right);head.Children.Add(resultAction);
            if(!together && round.Parent is string parent && OtherVersions().FirstOrDefault(r=>r.Id==parent) is {} prior)
            {
                var compare=Control("与上版比较",()=>CompareReview(prior.Id,Math.Min(first,prior.Variants.Length-1)));
                compare.ToolTip=prior.Edition;
                DockPanel.SetDock(compare,Dock.Right);head.Children.Add(compare);
            }
            var question=Text(round.Question??"",16,true);
            question.ToolTip=round.Question;
            question.Margin=new Thickness(23,0,20,7);
            DockPanel.SetDock(question,Dock.Top);
            layout.Children.Add(question);
        }
        receipt=Text(session.State(),13);
        receipt.ToolTip=session.ThreadId;receipt.MaxWidth=315;
        receipt.Foreground=Surface.Solid("#F9AA92");
        receipt.Margin=new Thickness(5,0,20,0);
        DockPanel.SetDock(receipt,Dock.Right);head.Children.Add(receipt);
        var heading=Text(round.Project+"     /     "+round.Edition,18,true);
        heading.ToolTip=heading.Text;
        head.Children.Add(heading);

        var footer=session.Modern?ModernFeedback(session):FeedbackFooter(session);
        DockPanel.SetDock(footer,Dock.Bottom);layout.Children.Add(footer);
        var stage=new DockPanel();
        var bottom=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,8,0,10)};
        DockPanel.SetDock(bottom,Dock.Bottom);stage.Children.Add(bottom);
        Button ButtonFor(string title,Action action,bool selected=false,bool enabled=true)
        {
            var b=Control(title,action,selected);
            if(!selected) b.Background=Surface.Solid("#37393D");
            b.IsEnabled=enabled;
            b.Padding=new Thickness(8,7,8,7);b.Margin=new Thickness(0,0,5,0);
            bottom.Children.Add(b);
            return b;
        }
        bool multiple=!session.Modern || count>1;
        if(multiple)ButtonFor("←",()=>StepReview(-1),false,first>0);
        if(multiple || together || OtherVersions().Any())
            ButtonFor(together?"单张看":"并排看",()=>TogglePair(ActiveIndex),false,count>1 || session.Modern);
        if(multiple)ButtonFor("→",()=>StepReview(1),false,first+(together && !session.Modern?2:1)<count);
        var retain=ButtonFor("框选保留",()=>{markMode="keep";RenderSection();},markMode=="keep");
        if(markMode=="keep")retain.Background=Surface.Solid("#25634C");
        ButtonFor("框选修改",()=>{markMode="change";RenderSection();},markMode=="change");
        if(!session.Whole)ButtonFor("全部不用",()=>{
            if(session.Modern)
            {
                for(int i=0;i<count;i++)session.SetDecision(i,"reject");
                WriteDecision();
                return;
            }
            if(session.Choices.Any(c=>c.Marks.Count>0) &&
                MessageBox.Show(this,"全部不用会移除本轮所有框选和框内批注，保留文字意见。继续吗？","全部不用",
                    MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            for(int i=0;i<count;i++)session.Choices[i]=session.Choices[i] with {Decision="reject",Marks=[]};
            if(session.Intent=="revise")session.Intent="explore";
            WriteDecision();
        });
        var host=new Grid();
        host.Children.Add(layout);
        var sidebar=ReviewSidebar(session,round.Variants[ActiveIndex].Notes,host,layout);
        foreach(var area in new FrameworkElement[]{stage,sidebar,footer})
            area.PreviewMouseLeftButtonDown+=(_,_)=>NoteReviewVisit(session);
        DockPanel.SetDock(sidebar,Dock.Right);
        layout.Children.Add(sidebar);
        layout.Children.Add(stage);
        var grid=new UniformGrid{Rows=1,Columns=together?2:1,Margin=new Thickness(16,0,16,0)};
        stage.Children.Add(grid);
        DockPanel? leftBar=null;
        for(int n=0;n<grid.Columns;n++)
        {
            int i=n==0?first:RightIndex;
            var side=n==1?comparison??session:session;
            bool historical=side!=session;
            var variant=side.Round.Variants[i];
            var pick=side.Choices[i];
            var panel=new DockPanel{Margin=new Thickness(6,0,6,0)};
            if(session.Modern)
            {
                var caption=PreviewSelector(side,i,n==1);
                DockPanel.SetDock(caption,Dock.Top);panel.Children.Add(caption);
            }
            if(historical)
            {
                // Reserve the same space as the left controls so both images share a center line.
                var space=new Border{Margin=leftBar!.Margin};
                space.SetBinding(HeightProperty,new System.Windows.Data.Binding("ActualHeight"){Source=leftBar});
                DockPanel.SetDock(space,Dock.Bottom);panel.Children.Add(space);
                panel.Children.Add(Photo(side.Pictures[i]));
                grid.Children.Add(panel);
                continue;
            }
            var bar=new DockPanel{Margin=new Thickness(0,12,0,0)};
            if(n==0)leftBar=bar;
            DockPanel.SetDock(bar,Dock.Bottom);panel.Children.Add(bar);
            void Option(string label,string value)
            {
                var b=Control(label,()=>{
                    string decision=pick.Decision==value?"open":value;
                    if(session.Modern)
                    {
                        session.SetDecision(i,decision);
                        notesOffset=together && i==RightIndex?1:0;
                        WriteDecision();
                        return;
                    }
                    if(decision=="reject" && pick.Marks.Any(m=>m.Feedback.Length>0) &&
                        MessageBox.Show(this,"否决整稿会移除这张稿上的框内批注。继续吗？","不用",
                            MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    session.Choices[i]=session.Choices[i] with {Decision=decision,Marks=decision=="reject"?[]:pick.Marks};
                    if(session.Intent=="revise" && session.Choices.All(c=>c.Decision=="reject"))session.Intent="explore";
                    WriteDecision();
                });
                b.Background=pick.Decision==value ? value=="keep"?Surface.Solid("#25634C"):Accent :Surface.Solid("#343638");
                b.Padding=new Thickness(12,7,12,7);
                b.Margin=new Thickness(6,0,0,0);
                DockPanel.SetDock(b,Dock.Right);
                bar.Children.Add(b);
            }
            Option(pick.Decision=="reject"?"已否决":session.Whole?"整份不用":"不用","reject");
            if(!session.Whole)Option(pick.Decision=="keep"?"已选中":"选这版","keep");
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
            var name=Text(session.Modern?"":$"{i+1:00} / {count:00}     {round.Variants[i].Title}",14);
            name.ToolTip=round.Variants[i].Notes==null?"此稿未附设计依据":round.Variants[i].Title;
            bar.Children.Add(name);
            var layer=new Canvas{Width=photo.PixelWidth,Height=photo.PixelHeight,Cursor=Cursors.Cross,
                Background=Brushes.White,ClipToBounds=true,ToolTip="在图上拖框标记。绿色保留，橙色修改。双击切换单张与并排。"};
            image.Width=layer.Width;image.Height=layer.Height;
            layer.Children.Add(image);
            AddMarks(layer,i);
            FrameworkElement view=layer;
            if(!together && pageFocus is {} page && variant.Pages?.FirstOrDefault(p=>p.Page==page) is {} target)
            {
                var clip=new Canvas{Width=layer.Width*target.W,Height=layer.Height*target.H,ClipToBounds=true};
                Canvas.SetLeft(layer,-layer.Width*target.X);Canvas.SetTop(layer,-layer.Height*target.Y);
                clip.Children.Add(layer);
                view=clip;
            }
            panel.Children.Add(new Viewbox{Stretch=Stretch.Uniform,Child=view});
            grid.Children.Add(panel);
        }
        return host;
    }

    internal void RegionChosen(int index,string mode,Rect area)
    {
        if(review==null || activeVoice!=null)return;
        var variant=review.Round.Variants[index];
        if(review.Modern && variant.Pages is {Length:>0} && ReviewPageAt(variant,area)==null)
        {
            if(receipt!=null)receipt.Text="请在单页内框选，避开空白格";
            return;
        }
        notesOffset=together && index==RightIndex?1:0;
        feedbackClosed=false;
        var choice=review!.Choices[index];
        focusMark=choice.Marks.Count;
        choice.Marks.Add(new Mark(mode,area.X,area.Y,area.Width,area.Height));
        if(!review.Modern && choice.Decision=="reject") review.Choices[index]=choice with {Decision="open"};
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
        var marks=review!.Choices[index].Marks;
        for(int i=0;i<marks.Count;i++)
        {
            int pos=i;
            var mark=marks[pos];
            var region=Piece.Project(new Rect(mark.X,mark.Y,mark.W,mark.H),bounds);
            Place(Outline(mark.Kind),region);
            double size=Math.Min(Math.Max(layer.Width,layer.Height)/21, Math.Min(layer.Width,layer.Height)/5);
            var label=new Border{Background=Surface.Solid(mark.Kind=="keep"?"#155A43":"#A62E18"),
                Padding=new Thickness(size*.24,size*.09,size*.24,size*.09),Cursor=Cursors.Hand,
                ToolTip=string.IsNullOrWhiteSpace(mark.Feedback)?"点击编辑批注":mark.Feedback,
                Child=new TextBlock{Text=region.Top<size?(pos+1).ToString("00"):MarkName(pos,mark),FontSize=size*.58,FontWeight=FontWeights.Bold,Foreground=Brushes.White}};
            label.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            double w=label.DesiredSize.Width,h=label.DesiredSize.Height;
            double left=Math.Min(region.Left,bounds.Width-w);
            double top=region.Top-h;
            // Keep the index outside the marked detail whenever space permits.
            if(top<0)
            {
                top=region.Top;
                if(region.Right+w<=bounds.Width)left=region.Right;
                else if(region.Left>=w)left=region.Left-w;
                else if(region.Bottom+h<=bounds.Bottom)top=region.Bottom;
            }
            Canvas.SetLeft(label,Math.Max(0,left));
            Canvas.SetTop(label,Math.Clamp(top,0,Math.Max(0,bounds.Height-h)));
            label.MouseLeftButtonDown+=(_,e)=>{
                e.Handled=true;
                notesOffset=together && index==RightIndex?1:0;
                feedbackClosed=false;focusMark=pos;RenderSection();
            };
            layer.Children.Add(label);
        }
        Point start=default;
        Rectangle? active=null;
        layer.MouseLeftButtonDown+=(_,e)=>{
            if(e.ClickCount==2 && (together || review.Pictures.Length>1 || review.Modern && OtherVersions().Any()))
            {
                TogglePair(index);
                return;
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
