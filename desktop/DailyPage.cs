using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;

namespace DesignAtlas;

public partial class MainWindow
{
    private string? dailyDate;
    private Action? refreshEagle;
    private readonly DispatcherTimer dailyTimer=new(){Interval=TimeSpan.FromMinutes(1)};
    private static readonly Brush Forest=Surface.Solid("#153E36"),Mint=Surface.Solid("#C1D9C9");
    private static readonly Regex WorkHeading=new(@"^(\d{1,2})[\.、．]\s*(.+)$");
    private static readonly Regex SourceLink=new(@"https?://[^\s<>""「」。，、；）]+");

    private void WatchDaily()
    {
        var day=DailyIssue.Beijing.Date;
        dailyTimer.Tick+=(_,_)=>
        {
            if(section is "图谱" or "收藏" && CheckTopics() && Reader.Content is ScrollViewer shelf)
            {
                var offset=shelf.VerticalOffset;
                RenderSection();
                if(Reader.Content is ScrollViewer updated)
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>updated.ScrollToVerticalOffset(offset));
            }
            var before=library.Issues;
            bool error=library.DailyError;
            library.ReloadDaily();
            bool changed=error!=library.DailyError || !before.SequenceEqual(library.Issues);
            if(changed) DailyButton.Content="每日研究  •";
            if(section=="图谱" && category==2 && (changed || day!=DailyIssue.Beijing.Date))
            {
                var position=DailyScroll()?.VerticalOffset??0;
                Reader.Content=DailyPage();
                if(DailyScroll() is ScrollViewer page)
                    Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>page.ScrollToVerticalOffset(position));
            }
            else if(section=="图谱" && category==2) refreshEagle?.Invoke();
            day=DailyIssue.Beijing.Date;
        };
        dailyTimer.Start();
        Closed+=(_,_)=>dailyTimer.Stop();
    }

    private ScrollViewer? DailyScroll()=>(Reader.Content as DockPanel)?.Children.OfType<ScrollViewer>().LastOrDefault();

    private FrameworkElement DailyPage()
    {
        DailyButton.Content="每日研究";
        var all=library.Issues;
        var issue=all.FirstOrDefault(i=>i.Date==dailyDate)??all.FirstOrDefault();
        dailyDate=issue?.Date;
        var today=DailyIssue.Beijing.ToString("yyyy-MM-dd");
        var page=new DockPanel{Background=Ivory};
        var rail=new StackPanel{Margin=new Thickness(19,26,15,22)};
        var side=new ScrollViewer{Content=rail,Width=212,Background=Forest,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        DockPanel.SetDock(side,Dock.Left);
        page.Children.Add(side);
        Button Link(string label,Action act)
        {
            var button=Control(label,act);
            button.HorizontalAlignment=HorizontalAlignment.Left;
            button.Background=Brushes.Transparent;
            button.Padding=new Thickness(0,6,0,6);
            return button;
        }
        var back=Link("←   设计图谱",()=>{category=lastShelf;RenderSection();});
        back.Foreground=Mint;
        rail.Children.Add(back);
        var dateLabel=Copy("每日研究",27,Brushes.White,true);
        dateLabel.Margin=new Thickness(0,20,0,0);
        rail.Children.Add(dateLabel);
        var number=Copy((dailyDate??today)[5..].Replace('-','.'),58,Surface.Solid("#FFBE86"),true);
        number.FontFamily=new FontFamily("Georgia");
        rail.Children.Add(number);
        rail.Children.Add(Copy(dailyDate??"暂无本机记录",14,Mint));
        var schedule=Copy("09:00   Dot 云端研究\n10:00   本机核对与同步",13,Mint);
        schedule.LineHeight=22;
        rail.Children.Add(schedule);
        var refresh=Link("刷新记录   ↻",()=>{dailyDate=null;RenderSection();});
        refresh.ToolTip="重读本机记录，检查最新一期与 Eagle 的内容。不会改写资料。";
        rail.Children.Add(refresh);
        var dates=Copy("按日期阅读",14,Mint,true);
        dates.Margin=new Thickness(0,28,0,10);
        rail.Children.Add(dates);
        if(!all.Any(i=>i.Date==today)) rail.Children.Add(Copy($"{today}   尚未收到",13,Mint));
        string newer=today;
        foreach(var row in all)
        {
            int missing=DailyIssue.MissingBetween(newer,row.Date);
            if(missing>0) rail.Children.Add(Copy($"中间 {missing} 天暂无本机记录",13,Mint));
            newer=row.Date;
            var item=Link("",()=>{dailyDate=row.Date;RenderSection();});
            var label=Copy(row.Date+"    "+(row==all[0]?"最新":"")+"\n"+(row.Verified?row.Title:row.State),
                14,row==issue?Surface.Solid("#FFBE86"):Brushes.White,row==issue);
            label.Width=158;label.LineHeight=22;label.Margin=new Thickness(0);
            item.Content=label;
            rail.Children.Add(item);
        }
        var content=new StackPanel{Margin=new Thickness(32,23,32,55),MaxWidth=1220};
        var scroll=new ScrollViewer {Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalContentAlignment=HorizontalAlignment.Stretch};
        page.Children.Add(scroll);
        var status=new WrapPanel();
        content.Children.Add(status);
        var check=Copy(issue?.State??"暂无日稿",14,issue?.Verified==true?Forest:Accent,true);
        check.Margin=new Thickness(0,0,26,6);
        status.Children.Add(check);
        var eagle=Copy("Eagle   /   正在回读…",14,Forest,true);
        status.Children.Add(eagle);
        async void CheckEagle()
        {
            var state=await EagleReader.Check(issue);
            eagle.Text="Eagle   /   "+state;
            eagle.Foreground=state.EndsWith("条目一致")?Forest:Accent;
        }
        refreshEagle=CheckEagle;
        CheckEagle();
        if(library.DailyError) content.Children.Add(Copy("记录目录暂时无法读取，当前为上次载入的内容。",14,Accent));
        if(issue?.HasReceipt==true)
        {
            var verified=DateTimeOffset.TryParse(issue.VerifiedAt,out var stamp)
                ?stamp.ToOffset(TimeSpan.FromHours(8)).ToString("yyyy-MM-dd HH:mm"):"时间未记录";
            var proof=Copy("上次同步核验   "+verified,13,Brushes.DimGray);
            proof.Margin=new Thickness(20,0,0,6);
            proof.ToolTip=$"Eagle 条目   {issue.Item}\nSHA-256   {issue.Hash}\n来源版本   {issue.Blob}";
            status.Children.Add(proof);
        }
        if(issue is {Verified:true,HasReceipt:false}) content.Children.Add(Copy("未找到完整的 Eagle 同步凭据。",13,Accent));
        if(issue?.Verified!=true)
        {
            content.Children.Add(Copy(issue==null?"等待首份日稿":"本期暂未开放阅读",29,null,true));
            content.Children.Add(Copy("核验通过后会在这里显示。可刷新本机记录，或从左侧阅读往期。",16));
            return page;
        }
        var title=Copy(issue.Title,34,Forest,true);
        title.FontFamily=new FontFamily("Noto Serif SC, Microsoft YaHei UI");
        title.Margin=new Thickness(0,6,0,15);
        content.Children.Add(title);
        var links=new WrapPanel{Margin=new Thickness(0,0,0,6)};
        content.Children.Add(links);
        var text=new StackPanel();
        content.Children.Add(text);
        var art=DailyArt.Read(library.ArtRoot,issue);
        var lines=issue.Body.ReplaceLineEndings("\n").Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        static bool Chapter(string s)=>s.StartsWith("深研") || s.StartsWith("中文试排") || s=="周日复核";
        bool inWorks=true;
        bool first=true;
        for(int lineIndex=0;lineIndex<lines.Length;lineIndex++)
        {
            string line=lines[lineIndex];
            var match=WorkHeading.Match(line);
            bool heading=Chapter(line);
            if(heading) inWorks=false;
            if(inWorks && Regex.IsMatch(line,@"^[一二三四五六七八九十\d]+件作品$")) continue;
            if(heading || inWorks && match.Success)
            {
                string label=heading?line.Split('｜')[0]:int.Parse(match.Groups[1].Value).ToString("00");
                var item=Copy(heading?line:label+"     "+match.Groups[2].Value,22,Forest,true);
                item.Margin=new Thickness(0,22,0,12);
                FrameworkElement anchor=item;
                if(!heading && art.Count>0)
                {
                    var notes=lines.Skip(lineIndex+1).TakeWhile(s=>!Chapter(s) && !WorkHeading.IsMatch(s)).ToList();
                    var sources=notes.SelectMany(s=>SourceLink.Matches(s).Select(m=>m.Value)).ToHashSet();
                    var illustrations=art.Where(p=>sources.Contains(p.Source)).ToArray();
                    if(illustrations.Length>0)
                    {
                        anchor=DailySpread(issue,illustrations,item,notes);
                        lineIndex+=notes.Count;
                    }
                }
                text.Children.Add(anchor);
                var jump=Control(heading?label:"作品 "+label,()=>scroll.ScrollToVerticalOffset(anchor.TranslatePoint(new Point(),content).Y+8));
                jump.ToolTip=line;jump.Background=Forest;jump.Padding=new Thickness(11,6,11,6);
                jump.Margin=new Thickness(0,0,6,6);
                links.Children.Add(jump);
            }
            else
            {
                var paragraph=ArticleText(line,first);
                if(first && art.Count>0 && line.StartsWith("主线"))
                {
                    var lead=new Expander{Header="本期导读",Foreground=Forest,FontSize=14,Padding=new Thickness(0,6,0,0),
                        Margin=new Thickness(0,0,0,12),Content=paragraph};
                    text.Children.Add(lead);
                }
                else text.Children.Add(paragraph);
            }
            first=false;
        }
        var top=Link("↑   回到本期标题",()=>scroll.ScrollToTop());
        top.Foreground=Forest;
        text.Children.Add(top);
        return page;
    }

    private static TextBlock ArticleText(string line,bool lead)
    {
        bool source=SourceLink.IsMatch(line);
        var block=Copy("",source?14:lead?18:16,source?Brushes.DimGray:Charcoal);
        block.LineHeight=source?25:30;
        int cursor=0;
        foreach(Match match in SourceLink.Matches(line))
        {
            if(!Uri.TryCreate(match.Value,UriKind.Absolute,out var uri) || uri.Scheme is not ("http" or "https") ||
                uri.UserInfo.Length>0 || uri.IsLoopback) continue;
            block.Inlines.Add(new Run(line[cursor..match.Index]));
            var link=new Hyperlink(new Run(uri.Host+" ↗")){ToolTip=uri.AbsoluteUri,Foreground=Accent};
            link.Click+=(_,_)=>
            {
                try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true}); }
                catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                { MessageBox.Show("无法打开原作来源。\n"+uri.AbsoluteUri,"每日研究"); }
            };
            block.Inlines.Add(link);
            cursor=match.Index+match.Length;
        }
        block.Inlines.Add(new Run(line[cursor..]));
        return block;
    }
}
