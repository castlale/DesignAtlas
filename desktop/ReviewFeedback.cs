using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesignAtlas;

public partial class MainWindow
{
    private TextBlock? feedbackHint;
    private bool feedbackClosed, saveFailed;
    private int? focusMark;
    private static readonly (string Id,string Label)[] ReviewActions =
    [
        ("revise","修改并继续"),("explore","重新探索"),("discuss","先讨论"),("finalize","确认定稿")
    ];

    private readonly Dictionary<string,Button> modernActions=[];
    private Button? retryAction,withdrawAction;

    private void RefreshModernActions(ReviewExchange session)
    {
        if(session!=review || feedbackHint==null || !session.Modern)return;
        bool idle=activeVoice==null;
        bool sent=session.Revision!=null && !session.Edited && !session.Conflict && session.Phase!="withdrawn";
        string operation=session.Whole?"定稿仅限本地，不发布":"可直接提意见，定稿只在本机生效";
        var selected=session.Choices.Select((c,i)=>(c,i)).Where(p=>p.c.Decision=="keep")
            .Select(p=>session.Round.Variants[p.i].Group??$"{p.i+1:00}").Distinct().ToArray();
        if(session.StaleDraft)operation="决定有更新，核对后再发送";
        else if(session.Conflict)operation="决定有分歧，核对后重新选择";
        else if(sent)operation=session.CurrentSummary??session.State();
        else if(session.Choices.Any(c=>c.Marks.Any(m=>m.Kind=="change")))operation="有待修改的区域，暂不能定稿";
        else if(session.Choices.Any(c=>c.Decision=="reject") && session.Whole)operation="已否决整稿，保留局部意见";
        else if(selected.Length>0 && !session.Whole)operation="已选 "+string.Join("、",selected)+"  ·  请选择下一步";
        if(receipt!=null)
        {
            receipt.Text=saveFailed?"未能保存，请重试":session.State();
            receipt.ToolTip=string.Join("\n",new[]{receipt.Text,session.ProgressHint,session.ThreadId}
                .Where(s=>!string.IsNullOrWhiteSpace(s)));
            AutomationProperties.SetHelpText(receipt,session.ProgressHint);
            AutomationProperties.SetName(receipt,receipt.Text);
        }
        feedbackHint.Text=operation;
        feedbackHint.ToolTip=session.StaleDraft || session.Conflict?session.CurrentSummary:operation;
        foreach(var (id,b) in modernActions)
        {
            string? why=session.BlockedFor(id);
            bool duplicate=sent && session.Intent==id;
            if(id=="revise")b.Content=!session.Whole && selected is [{Length:<=3}] && !sent
                ?$"按 {selected[0]} 继续做":"发送修改意见";
            b.IsEnabled=idle && !saveFailed && !duplicate && why==null;
            b.ToolTip=why??(duplicate?"这条决定已发送":id switch
            {
                "finalize"=>"只确认当前版本的本地定稿，不授权发布。",
                "discuss"=>"只在原对话答复问题，不修改稿件。",
                "explore"=>"保留指定细节，换方向探索。点击直接发送。",
                _=>"把本轮选择和意见发给原对话修改。"
            });
        }
        if(resultAction!=null)
        {
            resultAction.Visibility=LinkedResult(session)!=null?Visibility.Visible:Visibility.Collapsed;
            resultAction.IsEnabled=idle && !saveFailed;
        }
        if(retryAction!=null)
        {
            retryAction.Content=saveFailed?"重试保存":"重试连接";
            retryAction.Visibility=saveFailed || session.Retry?Visibility.Visible:Visibility.Collapsed;
            retryAction.IsEnabled=idle;
        }
        if(withdrawAction!=null)
        {
            withdrawAction.Visibility=session.CanWithdraw?Visibility.Visible:Visibility.Collapsed;
            withdrawAction.IsEnabled=idle && !saveFailed;
        }
    }

    private FrameworkElement ModernFeedback(ReviewExchange session)
    {
        var row=new DockPanel{Margin=new Thickness(20,10,18,14)};
        var right=new StackPanel{Width=414,Margin=new Thickness(22,0,0,0)};
        DockPanel.SetDock(right,Dock.Right);row.Children.Add(right);
        var status=new DockPanel{Margin=new Thickness(0,0,0,6),Height=27};
        right.Children.Add(status);
        void Apply(Action action)
        {
            if(activeVoice!=null || review!=session)return;
            try{action();saveFailed=false;}
            catch(Exception ex) when(WorkspaceStore.Recoverable(ex) || ex is InvalidOperationException)
            {MessageBox.Show(this,ex.Message,"未完成操作");}
            RenderSection();
        }
        Button Edit(string title,Action action)
        {
            var button=Control(title,()=>Apply(action));
            button.Background=Brushes.Transparent;button.Foreground=ReviewPeach;
            button.Padding=new Thickness(6,1,6,1);button.Margin=new Thickness(0);
            button.FontSize=13;DockPanel.SetDock(button,Dock.Right);status.Children.Add(button);
            return button;
        }
        if(session.StaleDraft)
        {
            Edit("沿用草稿",session.RebaseDraft).ToolTip="以当前决定为基准保留本地编辑，仍需明确发送。";
            Edit("放弃草稿",session.DiscardDraft).ToolTip="删除尚未发送的草稿，恢复已提交的决定。";
        }
        else
        {
            withdrawAction=Edit("撤回本次",session.Withdraw);
            withdrawAction.ToolTip="撤回已发送的决定，保留本地草稿。已完成的操作不会自动回退。";
            retryAction=Edit("重试连接",()=>session.Persist(!saveFailed));
        }
        feedbackHint=Copy("",13,Surface.Solid("#D0D1D4"));
        feedbackHint.Margin=new Thickness(0);feedbackHint.TextWrapping=TextWrapping.NoWrap;
        feedbackHint.TextTrimming=TextTrimming.CharacterEllipsis;
        feedbackHint.VerticalAlignment=VerticalAlignment.Center;
        status.Children.Add(feedbackHint);
        int pages=session.Round.Variants.Sum(v=>v.Pages?.Length??1);
        string final=session.Round.Kind=="deck"?$"确认整份定稿 · {pages} 页":"确认定稿";
        var actions=new Grid{Height=49};
        right.Children.Add(actions);
        void Add(string id,string title,int weight)
        {
            int index=actions.ColumnDefinitions.Count;
            actions.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(weight,GridUnitType.Star)});
            var button=Control(title,()=>{
                if(activeVoice!=null || review!=session)return;
                session.Intent=id;
                WriteDecision(true);
            });
            button.Background=Surface.Solid(id=="revise"?"#41504C":"#37393D");
            button.FontSize=14;button.Padding=new Thickness(1);
            button.Margin=new Thickness(0,0,index==3?0:4,0);
            button.FontWeight=FontWeights.SemiBold;
            ToolTipService.SetShowOnDisabled(button,true);
            Grid.SetColumn(button,index);actions.Children.Add(button);modernActions.Add(id,button);
        }
        Add("revise","发送修改意见",105);
        Add("discuss","只讨论",66);
        Add("explore","重新探索",79);
        Add("finalize",final,session.Round.Kind=="deck"?150:90);
        var all=new StackPanel();
        var header=Explanation("本轮整体反馈",14,true,ReviewPeach);
        header.Margin=new Thickness(0,0,0,4);
        all.Children.Add(header);
        all.Children.Add(FeedbackEditor(session,"本轮整体反馈","写下意见，选择右侧操作发送",
            session.Feedback,4000,value=>session.Feedback=value));
        row.Children.Add(all);
        RefreshModernActions(session);
        return new Border{Background=Surface.Solid("#242528"),Child=row};
    }

    private void RefreshSend(ReviewExchange session)
    {
        if(session.Modern){RefreshModernActions(session);return;}
        if(confirmButton==null || feedbackHint==null)return;
        bool submitted=!session.Edited && session.Revision!=null;
        bool retry=submitted && session.Retry;
        string hint=session.Blocked ?? session.ActionName switch
        {
            "确认定稿"=>"本地定稿 "+string.Join("、", session.Choices.Select((c,i)=>c.Decision=="keep"?(i+1).ToString("00"):null).Where(x=>x!=null))+"，不发布",
            "先讨论"=>"只回复问题，暂不动稿",
            "重新探索"=>"保留指定细节，换个方向",
            _=>"修改后送回这里审核"
        };
        if(!session.Linked && session.Blocked==null)hint="手动轮次，仅保存，等待领取";
        if(submitted)hint=retry?"重试发送上次确认的反馈":session.ActionName+"   ·   本轮已确认";
        feedbackHint.Text=hint;
        feedbackHint.ToolTip=hint;
        confirmButton.Content=retry?"重试连接":submitted?"已确认":!session.Linked?"确认选择":
            session.Intent=="finalize"?"提交定稿":session.Intent=="discuss"?"发起讨论":"发送反馈  ↗";
        confirmButton.IsEnabled=activeVoice==null && session.Blocked==null && (!submitted || retry);
        confirmButton.ToolTip=hint;
        if(receipt!=null)receipt.Text=saveFailed?"未能保存，重试后再离开":session.State();
    }

    private FrameworkElement FeedbackEditor(ReviewExchange session,string title,string hint,string value,
        int limit,Action<string> update,bool focus=false)
    {
        var box=new TextBox{Text=value,MaxLength=limit,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,
            BorderThickness=new Thickness(0),Background=Brushes.Transparent,Foreground=Ivory,CaretBrush=Ivory,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontSize=15,Padding=new Thickness(9,7,8,7),
            MinHeight=61,MaxHeight=limit==4000?61:110,ToolTip=title+" · 最多 "+limit+" 字"};
        AutomationProperties.SetName(box,title);
        var placeholder=new TextBlock{Text=hint,FontSize=14,Foreground=Surface.Solid("#BCBFC4"),
            IsHitTestVisible=false,Margin=new Thickness(11,9,41,0),TextWrapping=TextWrapping.Wrap,
            Visibility=value.Length==0?Visibility.Visible:Visibility.Collapsed};
        var shell=new Grid();
        shell.Children.Add(box);shell.Children.Add(placeholder);
        var frame=new Border{Background=Surface.Solid("#34363A"),CornerRadius=new CornerRadius(5),
            BorderThickness=new Thickness(1),BorderBrush=Brushes.Transparent,Child=shell};
        AddVoice(session,box,frame,shell,title);
        box.GotKeyboardFocus+=(_,_)=>frame.BorderBrush=ReviewPeach;
        box.LostKeyboardFocus+=(_,_)=>frame.BorderBrush=Brushes.Transparent;
        // Text changes must not rebuild the page or interrupt an IME composition.
        box.TextChanged+=(_,_)=>{
            if(review!=session || closeSource!=null)return;
            NoteReviewVisit(session);
            placeholder.Visibility=box.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            update(box.Text);
            try {session.Persist(false);saveFailed=false;}
            catch(Exception ex) when(WorkspaceStore.Recoverable(ex)){saveFailed=true;frame.ToolTip=ex.Message;}
            RefreshSend(session);
        };
        if(focus)box.Loaded+=(_,_)=>box.Dispatcher.BeginInvoke(DispatcherPriority.Input,()=>{
            if(box.IsVisible){box.BringIntoView();box.Focus();box.CaretIndex=box.Text.Length;}
        });
        return frame;
    }

    private FrameworkElement FeedbackFooter(ReviewExchange session)
    {
        var row=new DockPanel{Margin=new Thickness(22,11,20,14)};
        var right=new StackPanel{Width=404,Margin=new Thickness(24,0,0,0)};
        DockPanel.SetDock(right,Dock.Right);row.Children.Add(right);
        var tabs=new System.Windows.Controls.Primitives.UniformGrid{Rows=1,Columns=4};
        foreach(var (id,title) in ReviewActions)
        {
            var tab=Control(title,()=>{
                if(session.Intent==id)return;
                session.Intent=id;
                WriteDecision();
            });
            tab.Margin=new Thickness(2,0,0,0);
            tab.Padding=new Thickness(3,6,3,6);
            if(id==session.Intent){
                tab.Background=Surface.Solid("#F0EAE1");tab.Foreground=Surface.Solid("#8E2C1B");
                tab.FontWeight=FontWeights.Bold;
            }
            tabs.Children.Add(tab);
        }
        right.Children.Add(tabs);
        var actions=new DockPanel{Margin=new Thickness(4,10,0,0)};
        confirmButton=Control("",()=>WriteDecision(true),true);
        confirmButton.Margin=new Thickness(0);
        confirmButton.MinWidth=116;
        confirmButton.Padding=new Thickness(14,9,14,9);
        DockPanel.SetDock(confirmButton,Dock.Right);actions.Children.Add(confirmButton);
        feedbackHint=Explanation("",13,false,Surface.Solid("#D0D1D4"));
        feedbackHint.VerticalAlignment=VerticalAlignment.Center;
        feedbackHint.Margin=new Thickness(0,0,8,0);
        actions.Children.Add(feedbackHint);right.Children.Add(actions);
        var all=new StackPanel();
        var header=Explanation("本轮整体反馈",14,true,ReviewPeach);
        header.Margin=new Thickness(0,0,0,4);
        all.Children.Add(header);
        all.Children.Add(FeedbackEditor(session,"本轮整体反馈","可以只写文字。希望整组稿件怎么改？",
            session.Feedback,4000,value=>session.Feedback=value));
        row.Children.Add(all);
        RefreshSend(session);
        return new Border{Background=Surface.Solid("#242528"),Child=row};
    }

    private void FeedbackDetails(StackPanel stack,ReviewExchange session,int index)
    {
        var choice=session.Choices[index];
        var variant=session.Round.Variants[index];
        string labelText=variant.Pages is {Length:>0}?PreviewName(session.Round,index):$"本稿意见   /   {index+1:00}";
        var toggle=Control(labelText+"     "+(feedbackClosed?"展开 ＋":"收起 −"),()=>{
            feedbackClosed=!feedbackClosed;
            RenderSection();
        });
        toggle.HorizontalAlignment=HorizontalAlignment.Left;
        toggle.Padding=new Thickness(0,2,8,5);
        toggle.Margin=new Thickness(0);
        toggle.Background=Brushes.Transparent;toggle.Foreground=ReviewPeach;toggle.FontWeight=FontWeights.Bold;
        stack.Children.Add(toggle);
        if(!feedbackClosed)
        {
            stack.Children.Add(FeedbackEditor(session,$"本稿意见 {index+1:00}",variant.Pages is {Length:>1}?"整张拼图意见，单页修改请框选":"只针对这张稿件的意见",choice.Feedback,2000,
                value=>session.Choices[index]=session.Choices[index] with {Feedback=value}));
            for(int i=0;i<choice.Marks.Count;i++)
            {
                int pos=i;
                var mark=choice.Marks[pos];
                var label=MarkName(pos,mark);
                if(ReviewPageAt(variant,new Rect(mark.X,mark.Y,mark.W,mark.H)) is {} page)
                    label+=$"  ·  第 {page} 页";
                var head=new DockPanel{Margin=new Thickness(0,10,0,4)};
                var remove=Control("移除",()=>{choice.Marks.RemoveAt(pos);WriteDecision();});
                remove.Background=Brushes.Transparent;remove.Padding=new Thickness(6,2,4,2);remove.Margin=new Thickness(0);
                DockPanel.SetDock(remove,Dock.Right);head.Children.Add(remove);
                var caption=Explanation(label,14,true,Surface.Solid(mark.Kind=="keep"?"#70D9AE":"#FFAA90"));
                caption.Margin=new Thickness(0);
                head.Children.Add(caption);stack.Children.Add(head);
                stack.Children.Add(FeedbackEditor(session,label,"补充这个区域的要求（选填）",mark.Feedback,1000,
                    value=>choice.Marks[pos]=choice.Marks[pos] with {Feedback=value},focusMark==pos));
            }
            focusMark=null;
        }
        stack.Children.Add(new Border{Height=20});
    }
    private static string MarkName(int pos,Mark mark)=>$"{pos+1:00}    "+(mark.Kind=="keep"?"保留":"修改");
}
