using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Automation;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Security.Cryptography;

namespace DesignAtlas;

public partial class MainWindow
{
    private sealed record Issue(int Key, string Code, string Title, string Intro, string Text, string Experiment,
        string Layout, List<Study> Plates, Topic? Native=null);
    private IEnumerable<Issue> ShelfIssues()
    {
        foreach(int key in new[]{0,1})
        {
            bool swiss=key==0;
            var plates=library.Works.Where(w=>w.Category==key).ToList();
            if(plates.Count==0) continue;
            var text=Path.Combine(library.Root,swiss?"00.txt":"m-00.txt");
            string article="";
            try {article=File.ReadAllText(text);} catch(IOException){} catch(UnauthorizedAccessException){}
            yield return new(key,swiss?"001":"002",swiss?"瑞士国际主义":"孟菲斯",
                swiss?"从街对面看见四个圆，走近才读到节目单。网格怎样安排两次阅读？":
                      "书架伸出手臂，台灯踩上轮子。形状和颜色怎样让日常物件有了性格？",
                article,Path.Combine(library.Root,swiss?"Swiss-001.html":"Memphis-002.html"),swiss?"swiss":"memphis",plates);
        }
        foreach(var (key,t) in library.Topics)
            yield return new(key,t.Code,t.Title,t.Summary,t.Article,t.Html,t.Layout,t.Works,t);
    }

    private static TextBlock LabelText(string s,double size,Brush ink,bool bold=false)
    {
        var label=Copy(s,size,ink,bold);
        label.Margin=new Thickness(0);
        label.VerticalAlignment=VerticalAlignment.Center;
        return label;
    }
    private Button ShelfAction(string name,Action click,Brush ink,Brush? paper=null)
    {
        var b=Control(name,click);
        b.Style=(Style)FindResource("ShelfButton");
        b.Foreground=ink;
        b.Background=paper??Brushes.Transparent;
        b.Padding=new Thickness(0);
        b.Margin=new Thickness(0);
        return b;
    }
    private void AtlasShelf(StackPanel body)
    {
        var issues=ShelfIssues().ToList();
        if(issues.Count==0){body.Children.Add(Copy("本机尚未载入专题。",20));return;}
        var issue=issues.FirstOrDefault(x=>x.Key==category)??issues[0];
        lastShelf=category=issue.Key;
        var line=new DockPanel{Margin=new Thickness(0,0,0,14)};
        var counts=LabelText($"{issues.Count} 个专题     /     {issues.Sum(x=>x.Plates.Count)} 件作品",14,Brushes.DimGray);
        DockPanel.SetDock(counts,Dock.Right);
        line.Children.Add(counts);
        line.Children.Add(LabelText("设计图谱",34,Charcoal,true));
        body.Children.Add(line);
        var filters=new WrapPanel{Margin=new Thickness(0,0,0,16)};
        foreach(var entry in issues)
        {
            bool on=entry.Key==category;
            var button=ShelfAction(entry.Title,()=>{
                if(category==entry.Key) return;
                Transition(Math.Sign(entry.Key-category));
                category=entry.Key;
                RenderSection();
            },on?Accent:Charcoal);
            var tab=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,5,0,8)};
            var code=LabelText(entry.Code,13,on?Accent:Brushes.DimGray,true);
            code.FontFamily=new FontFamily("Consolas");
            tab.Children.Add(code);
            var name=LabelText(entry.Title,16,on?Accent:Charcoal,true);
            name.Margin=new Thickness(8,0,0,0);
            name.MaxWidth=260;
            tab.Children.Add(name);
            button.Content=new Border{Child=tab,BorderBrush=on?Accent:Brushes.Transparent,BorderThickness=new Thickness(0,0,0,3)};
            button.Margin=new Thickness(0,0,25,3);
            AutomationProperties.SetName(button,entry.Code+" "+entry.Title+(on?" 已选中":""));
            filters.Children.Add(button);
        }
        body.Children.Add(filters);
        if(library.TopicErrors>0) body.Children.Add(Copy($"有 {library.TopicErrors} 个专题待核验。",14,Accent));
        AddIssueGuide(body,issue);
        var grid=new UniformGrid{Columns=4,Margin=new Thickness(-11,0,-11,0)};
        body.Children.Add(grid);
        var frames=new List<Border>();
        foreach(var plate in issue.Plates)
        {
            var button=ShelfAction(plate.Title,()=>{current=library.Works.IndexOf(plate);GoToSection("灵感");},Charcoal);
            button.Margin=new Thickness(9,0,9,25);
            button.VerticalAlignment=VerticalAlignment.Top;
            button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            var block=new StackPanel();
            var picture=plate.Photo(760);
            var frame=new Border{Height=195,Background=Surface.Solid(issue.Key==1?"#FFFFFF":"#EDEAE3"),ClipToBounds=true};
            if(picture!=null) frame.Child=issue.Native is null?Photo(picture):StudyImage(picture,issue.Native,plate);
            else frame.Child=LabelText("图例待补",14,Brushes.DimGray);
            block.Children.Add(frame);
            frames.Add(frame);
            var caption=new DockPanel{Margin=new Thickness(0,10,0,0)};
            var index=LabelText($"{plate.Number:00}",15,Accent,true);
            index.FontFamily=new FontFamily("Consolas");
            index.Margin=new Thickness(0,3,10,0);
            index.VerticalAlignment=VerticalAlignment.Top;
            caption.Children.Add(index);
            var detail=new StackPanel();
            detail.Children.Add(LabelText(plate.Title,16,Charcoal,true));
            var meta=LabelText(plate.Name+"   "+plate.Year,13,Surface.Solid("#61615E"));
            meta.Margin=new Thickness(0,3,0,0);
            detail.Children.Add(meta);
            caption.Children.Add(detail);
            block.Children.Add(caption);
            button.Content=block;
            AutomationProperties.SetName(button,$"{issue.Code} 第 {plate.Number} 件 {plate.Title}");
            grid.Children.Add(button);
        }
        grid.SizeChanged+=(_,e)=>{
            double width=e.NewSize.Width;
            grid.Columns=width<1020?3:4;
            double h=Math.Round(Math.Clamp((width/grid.Columns-22)*.64,150,204));
            foreach(var frame in frames) frame.Height=h;
        };
    }
    private void AddIssueGuide(StackPanel body,Issue issue)
    {
        var (paper,ink,accent)=issue.Layout switch {
            "swiss" => (Surface.Solid("#C43121"),Brushes.White,Brushes.White),
            "memphis" => (Surface.Solid("#F6CC7D"),Surface.Solid("#262032"),Surface.Solid("#262032")),
            _=>EditionColors(issue.Layout)
        };
        var banner=new DockPanel{Background=paper,MinHeight=126,Margin=new Thickness(0,0,0,24)};
        var art=IssueArt(issue.Layout,accent);
        DockPanel.SetDock(art,Dock.Left);
        banner.Children.Add(art);
        var actions=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(14,14,25,14)};
        DockPanel.SetDock(actions,Dock.Right);
        var start=ShelfAction("从头研读     →",()=>{current=library.Works.IndexOf(issue.Plates[0]);GoToSection("灵感");},paper,accent);
        start.FontSize=16;start.FontWeight=FontWeights.Bold;start.Padding=new Thickness(16,9,16,9);
        actions.Children.Add(start);
        var secondary=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,9,0,0)};
        var article=new StackPanel{MaxWidth=890,Margin=new Thickness(0,0,0,25),Visibility=Visibility.Collapsed,HorizontalAlignment=HorizontalAlignment.Left};
        var more=ShelfAction("全文与出处  ↓",()=>{
            if(article.Children.Count==0) BuildArticle(article,issue.Text);
            article.Visibility=article.IsVisible?Visibility.Collapsed:Visibility.Visible;
        },ink);
        article.IsVisibleChanged+=(_,_)=>more.Content=article.IsVisible?"收起全文    ↑":"全文与出处  ↓";
        more.IsEnabled=!string.IsNullOrWhiteSpace(issue.Text);
        more.Margin=new Thickness(0,0,18,0);
        secondary.Children.Add(more);
        var open=ShelfAction("交互实验  ↗",()=>{
            try
            {
                VerifyExperiment(issue);
                Process.Start(new ProcessStartInfo(issue.Experiment){UseShellExecute=true});
            }
            catch(Exception ex) when(WorkspaceStore.Recoverable(ex) || ex is System.ComponentModel.Win32Exception)
            { MessageBox.Show("无法核验或打开本机专题网页。","设计图谱"); }
        },ink);
        open.IsEnabled=File.Exists(issue.Experiment);
        secondary.Children.Add(open);
        actions.Children.Add(secondary);
        banner.Children.Add(actions);
        var lead=new StackPanel{Margin=new Thickness(24,16,12,16),VerticalAlignment=VerticalAlignment.Center};
        var title=new WrapPanel();
        title.Children.Add(LabelText(issue.Title,27,ink,true));
        var qty=LabelText($"  /  {issue.Plates.Count} 件",14,ink);
        qty.Margin=new Thickness(6,8,0,0);
        title.Children.Add(qty);
        lead.Children.Add(title);
        var intro=LabelText(issue.Intro,15,ink);
        intro.Margin=new Thickness(0,7,0,0);
        intro.LineHeight=23;
        lead.Children.Add(intro);
        banner.Children.Add(lead);
        banner.SizeChanged+=(_,e)=>art.Width=e.NewSize.Width<900?100:174;
        body.Children.Add(banner);
        body.Children.Add(article);
    }
    private static void VerifyExperiment(Issue issue)
    {
        if(issue.Native!=null){Topic.Verified(issue.Experiment,16_000_000);return;}
        string expected=issue.Key==0?"7298F4E054690F9CD25F3CD7B5F1487A6D5BEE262E0790B816029388CC9B56E5":"1AF77B785AB35049A29BC2F62058F0D8AFE35BD870FFDDB24E8EAD1B656AA1F8";
        var file=new FileInfo(issue.Experiment);
        if(file.Attributes.HasFlag(FileAttributes.ReparsePoint) || file.Length>16_000_000 ||
           Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(issue.Experiment)))!=expected)
            throw new InvalidDataException();
    }
    private static void BuildArticle(StackPanel panel,string text)
    {
        foreach(string original in text.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries))
        {
            if(original.Contains("file://") || original.Contains("](index.html)") || original.StartsWith("下载单文件")) continue;
            string line=Regex.Replace(original,@"\[([^\]]+)\]\((https://[^)]+)\)","$1  $2 ").Replace("**","");
            bool header=line.StartsWith('#') || Regex.IsMatch(line,@"^([0-9]{2}|[一二三四五六七八九十]+)　");
            panel.Children.Add(header?Copy(line.TrimStart('#',' '),20,Forest,true):ArticleText(line,false));
        }
    }
}
