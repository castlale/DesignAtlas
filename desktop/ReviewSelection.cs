using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace DesignAtlas;

public partial class MainWindow
{
    // The left side is always the editable version. An older version on the right
    // is read-only. It never shares the choice indices of the current version.
    private ReviewExchange? comparison;
    private Button? resultAction;
    private int rightPreview;
    private int? pageFocus;
    private int RightIndex=>review?.Modern==true?rightPreview:first+1;
    private int ActiveIndex=>together && notesOffset==1 && comparison==null?RightIndex:first;

    private Round? LinkedResult(ReviewExchange session)=>session.ResultId is string id
        ?inbox.FirstOrDefault(r=>r.Protocol==2 && r.Id==id && r.Work==session.Round.Work &&
            r.Parent==session.Round.Id && r.ParentRevision==session.Revision):null;

    private string PhaseOf(Round round)
    {
        if(round.Protocol!=2)return "legacy";
        try{return ReviewExchange.ReadPhase(FolderOf(round));}
        catch(Exception ex) when(WorkspaceStore.Recoverable(ex)){return "unavailable";}
    }

    private Round FirstReview()=>inbox.FirstOrDefault(r=>r.Protocol==2 &&
        PhaseOf(r) is "open" or "conflict" or "failed" or "unknown")??inbox[0];

    private void OpenRound(Round round)
    {
        if(activeVoice!=null || saveFailed)return;
        try{PickRound(round,true);RenderSection();}
        catch(Exception ex) when(WorkspaceStore.Recoverable(ex))
        { MessageBox.Show(this,ex.Message,"该轮预览无法打开"); }
    }

    private static MenuItem MenuEntry(string caption,string? tip=null)
    {
        var label=Copy(caption,14,SystemColors.MenuTextBrush);
        label.MaxWidth=535;
        label.TextWrapping=TextWrapping.NoWrap;
        label.TextTrimming=TextTrimming.CharacterEllipsis;
        label.Margin=new Thickness(0,3,5,3);
        return new MenuItem{Header=label,ToolTip=tip??caption};
    }

    private void History(Button source)
    {
        var menu=new ContextMenu {PlacementTarget=source,Placement=PlacementMode.Bottom};
        var duplicates=inbox.GroupBy(r=>(r.Project,r.Edition)).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet();
        MenuItem Row(Round r,string status="")
        {
            var subject=r.Project+"  /  "+r.Edition;
            if(duplicates.Contains((r.Project,r.Edition)))
            {
                var time=File.GetLastWriteTime(System.IO.Path.Combine(FolderOf(r),"request.json"));
                subject=$"{time:MM-dd HH:mm}  ·  {r.Id[..6]}    "+subject;
            }
            var row=MenuEntry(status+subject+(r.Question is {} q?"    ·    "+q:""),
                r.Question is {} question?subject+"\n"+question:subject);
            row.IsChecked=review?.Round==r;
            row.Click+=(_,_)=>OpenRound(r);
            return row;
        }
        var modern=inbox.Where(r=>r.Protocol==2).Select(r=>(Round:r,Phase:PhaseOf(r))).ToList();
        if(modern.Count>0)
        {
            var pending=modern.Where(r=>r.Phase is "open" or "conflict" or "unknown" or "failed").ToArray();
            menu.Items.Add(new MenuItem{Header=$"待处理  ·  {pending.Length}",IsEnabled=false});
            foreach(var (r,p) in pending)
                menu.Items.Add(Row(r,p switch
                {
                    "conflict"=>"有分歧    ","failed"=>"待重试    ","unknown"=>"待核实    ",
                    _=>r.Parent!=null?"新稿    ":""
                }));
            menu.Items.Add(new Separator());
            var active=modern.Where(r=>r.Phase is "submitted" or "queued" or "claimed" or "running").ToList();
            if(active.Count>0)
            {
                var running=MenuEntry($"处理中  ·  {active.Count}");
                foreach(var (r,p) in active)running.Items.Add(Row(r,p switch
                {
                    "queued"=>"已排队    ","claimed"=>"已领取    ","running"=>"处理中    ",_=>"已提交    "
                }));
                menu.Items.Add(running);
            }
            var history=MenuEntry("版本记录");
            foreach(var work in modern.GroupBy(r=>r.Round.Work))
            {
                var latest=work.First().Round;
                if(work.Count()==1) history.Items.Add(Row(latest));
                else
                {
                    string tag=duplicates.Contains((latest.Project,latest.Edition))?latest.Work![..6]+"    ":"";
                    var versions=MenuEntry($"{tag}{latest.Project}  /  {latest.Edition}    ·    {work.Count()} 轮");
                    foreach(var entry in work)versions.Items.Add(Row(entry.Round));
                    history.Items.Add(versions);
                }
            }
            menu.Items.Add(history);
        }
        if(inbox.Any(r=>r.Protocol==1))
        {
            var legacy=MenuEntry("旧版选稿记录");
            if(modern.Count>0)menu.Items.Add(legacy);
            foreach(var r in inbox.Where(r=>r.Protocol==1))
                (modern.Count>0?legacy.Items:menu.Items).Add(Row(r));
        }
        menu.IsOpen=true;
    }

    private IEnumerable<Round> OtherVersions()
    {
        if(review is not {Modern:true} session)yield break;
        var round=session.Round;
        foreach(var other in inbox.Where(r=>r.Protocol==2 && r.Id!=round.Id && r.Work==round.Work)
            .OrderByDescending(r=>r.Id==round.Parent))
            yield return other;
    }

    private void TogglePair(int index)
    {
        if(review==null || activeVoice!=null || saveFailed)return;
        if(!together && review.Modern)
        {
            if(review.Pictures.Length==1)
            {
                if(OtherVersions().FirstOrDefault() is {} other)CompareReview(other.Id,0);
                return;
            }
            var versions=review.Round.Variants;
            var preferred=Array.FindIndex(versions,v=>v.Group!=versions[index].Group);
            rightPreview=preferred>=0?preferred:(index+1)%versions.Length;
        }
        Transition(0);
        comparison=null;pageFocus=null;
        together=!together;
        first=together && !review.Modern?Math.Min(index,review.Pictures.Length-2):index;
        notesOffset=index-first;
        RenderSection();
    }

    internal void CompareReview(string roundId,int index)
    {
        if(review is not {Modern:true} session || saveFailed || activeVoice!=null)return;
        var r=inbox.FirstOrDefault(other=>other.Protocol==2 && other.Id==roundId && other.Work==session.Round.Work);
        if(r==null || index<0 || index>=r.Variants.Length)return;
        try
        {
            var other=r.Id==session.Round.Id?null:new ReviewExchange(modernInbox,r);
            if(other!=null && other.ThreadId!=session.ThreadId)
                throw new InvalidDataException("这两份稿件来自不同的对话。");
            if(other==null && index==first)
            {
                if(!together || comparison!=null)return;
                first=rightPreview;
            }
            comparison=other;
            rightPreview=index;together=true;
            pageFocus=null;
            notesOffset=0;
            RenderSection();
        }
        catch(Exception ex) when(WorkspaceStore.Recoverable(ex))
        { MessageBox.Show(this,ex.Message,"对照图无法打开"); }
    }

    private static string PreviewName(Round round,int index)
    {
        var v=round.Variants[index];
        string group=round.Kind=="options" && v.Group is {Length:>0}?$"方案 {v.Group}    ":"";
        if(v.Pages is {Length:>0} pages)
            return pages.Length==1?$"第 {pages[0].Page} 页":$"第 {pages[0].Page}–{pages[^1].Page} 页";
        return round.Variants.Length==1?v.Title:$"{group}{index+1:00} / {round.Variants.Length:00}    {v.Title}";
    }

    private FrameworkElement PreviewSelector(ReviewExchange side,int index,bool right)
    {
        var variant=side.Round.Variants[index];
        string text=PreviewName(side.Round,index);
        if(right && comparison!=null)text=$"只读  ·  {side.Round.Edition}    /    "+text;
        if(!right && side.Round.Variants.Length==1 && variant.Pages is not {Length:>1})
        {
            var caption=Copy(text,14,Ivory,true);
            caption.TextWrapping=TextWrapping.NoWrap;
            caption.TextTrimming=TextTrimming.CharacterEllipsis;
            caption.Margin=new Thickness(8,4,8,11);
            caption.TextAlignment=TextAlignment.Center;
            caption.ToolTip=text;
            return caption;
        }
        var button=Control("");
        button.Margin=new Thickness(0,0,0,7);
        button.Padding=new Thickness(8,4,8,4);
        button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        button.Background=Surface.Solid("#282A2D");
        var panel=new DockPanel();
        var action=Copy(right?"对照  ▾":"选择  ▾",13,ReviewPeach);
        action.Margin=new Thickness(8,0,0,0);
        DockPanel.SetDock(action,Dock.Right);panel.Children.Add(action);
        var label=Copy(text,14,Ivory,true);
        label.TextWrapping=TextWrapping.NoWrap;
        label.TextTrimming=TextTrimming.CharacterEllipsis;
        label.Margin=new Thickness(0);panel.Children.Add(label);
        button.Content=panel;
        button.ToolTip=text+(right?"\n切换对照图或同一作品的其他版本":"\n切换当前稿件");
        System.Windows.Automation.AutomationProperties.SetName(button,button.ToolTip.ToString());
        button.Click+=(_,_)=>{
            var menu=new ContextMenu{PlacementTarget=button,Placement=PlacementMode.Bottom};
            void AddPreviews(ItemCollection items,Round round)
            {
                for(int i=0;i<round.Variants.Length;i++)
                {
                    var slot=i;
                    var entry=MenuEntry(PreviewName(round,i),round.Variants[i].Title);
                    entry.IsChecked=side.Round.Id==round.Id && slot==index;
                    entry.Click+=(_,_)=>{
                        if(right)CompareReview(round.Id,slot);
                        else StepReview(slot-first);
                    };
                    if(right && round==review!.Round && slot==first && comparison!=null)entry.IsEnabled=false;
                    items.Add(entry);
                }
            }
            AddPreviews(menu.Items,review!.Round);
            if(right)
            {
                foreach(var r in OtherVersions())
                {
                    var version=MenuEntry("对照  /  "+r.Edition);
                    AddPreviews(version.Items,r);
                    menu.Items.Add(version);
                }
            }
            else if(!together && variant.Pages is {Length:>1} pages)
            {
                menu.Items.Add(new Separator());
                foreach(var p in pages)
                {
                    var open=MenuEntry($"放大第 {p.Page} 页");
                    open.Click+=(_,_)=>{pageFocus=p.Page;RenderSection();};
                    menu.Items.Add(open);
                }
                if(pageFocus!=null)
                {
                    var all=MenuEntry("查看整张拼图");
                    all.Click+=(_,_)=>{pageFocus=null;RenderSection();};
                    menu.Items.Add(all);
                }
            }
            menu.IsOpen=true;
        };
        return button;
    }

    internal static int? ReviewPageAt(PreviewFile variant,Rect area)
    {
        if(area.IsEmpty || area.Width<=0 || area.Height<=0)return null;
        const double epsilon=.000001;
        var page=variant.Pages?.FirstOrDefault(p=>area.X>=p.X-epsilon && area.Y>=p.Y-epsilon &&
            area.Right<=p.X+p.W+epsilon && area.Bottom<=p.Y+p.H+epsilon);
        return page?.Page;
    }
}
