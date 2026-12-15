using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DesignAtlas;

public partial class MainWindow
{
    private Button Bookmark(Study work)
    {
        var bookmark=Control(favorites.Contains(work.Id)?"取消收藏":"收藏");
        bookmark.Click+=(_,_)=>{
            if(!favorites.Remove(work.Id)) favorites.Add(work.Id);
            bookmark.Content=favorites.Contains(work.Id)?"取消收藏":"收藏";
            QueueSave();
        };
        return bookmark;
    }

    private void TopicHeader(StackPanel body,Topic topic)
    {
        var (paper,ink,accent)=EditionColors(topic.Layout);
        var banner=new DockPanel{Background=paper,Margin=new Thickness(0,0,0,6)};
        var start=Control("从头研读   →",()=>{current=library.Works.IndexOf(topic.Works[0]);GoToSection("灵感");});
        start.Background=accent;
        start.Foreground=paper;
        start.VerticalAlignment=VerticalAlignment.Center;
        start.Margin=new Thickness(12,0,26,0);
        DockPanel.SetDock(start,Dock.Right);
        banner.Children.Add(start);
        var lead=new StackPanel {Margin=new Thickness(26,14,10,12)};
        lead.Children.Add(Copy(topic.Title+"    /    "+(topic.Code.StartsWith('L')?"本机试刊 ":"专题 ")+topic.Code,24,accent,true));
        lead.Children.Add(Copy(topic.Summary,16,ink));
        banner.Children.Add(lead);
        body.Children.Add(banner);
        var open=Control("打开交互实验  ↗",()=>{
            try
            {
                Topic.Verified(topic.Html,16_000_000);
                Process.Start(new ProcessStartInfo(topic.Html){UseShellExecute=true});
            }
            catch(Exception e) when(WorkspaceStore.Recoverable(e) || e is System.ComponentModel.Win32Exception)
            { MessageBox.Show("无法核验或打开本机专题网页，请检查同步记录。","设计图谱"); }
        });
        open.HorizontalAlignment=HorizontalAlignment.Right;
        open.Padding=new Thickness(12,5,12,5);
        open.VerticalAlignment=VerticalAlignment.Top;
        open.ToolTip="用默认浏览器打开已核验的本地网页";
        var row=new DockPanel{Margin=new Thickness(0,4,0,10)};
        DockPanel.SetDock(open,Dock.Right);
        row.Children.Add(open);
        var article=new StackPanel { Margin=new Thickness(0,15,0,10),MaxWidth=860,HorizontalAlignment=HorizontalAlignment.Left };
        foreach(var line in topic.Article.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries))
        {
            bool heading=line.StartsWith('#');
            var text=heading?Copy(line.TrimStart('#',' '),21,Forest,true):ArticleText(line,false);
            article.Children.Add(text);
        }
        row.Children.Add(new Expander{Header="阅读专题全文与出处",Content=article,Foreground=Forest,FontSize=16});
        body.Children.Add(row);
    }

    private FrameworkElement TopicStudy(Study work,Topic topic)
    {
        var picture=work.Photo();
        if(picture!=null && work.Title.Length<=17 && work.Note.Length<=100 && work.Tip.Length<=52 &&
           topic.Title.Length<=24 && work.Name.Length<=21 && work.Author.Length+work.Year.Length<=36)
            return EditionSpread(topic,work,picture);
        var panel=new StackPanel {Margin=new Thickness(42,30,42,32),MaxWidth=1380};
        var nav=new WrapPanel {Margin=new Thickness(0,0,0,20)};
        nav.Children.Add(Control(origin=="收藏"?"回收藏":"看图谱",ReturnToIndex));
        nav.Children.Add(Bookmark(work));
        if(picture!=null) nav.Children.Add(Control("放到工作台",()=>BringToBoard(picture,work.Name),true));
        var prev=Control("←  上一件",()=>Turn(-1));
        var next=Control("下一件  →",()=>Turn(1));
        prev.IsEnabled=work.Number>1;
        next.IsEnabled=work.Number<topic.Works.Count;
        nav.Children.Add(prev);
        nav.Children.Add(next);
        panel.Children.Add(nav);
        panel.Children.Add(Copy($"{topic.Code}   /   {topic.Title}      {work.Number:00}  /  {topic.Works.Count:00}",15,Accent,true));
        var title=Copy(work.Title,32,Forest,true);
        title.FontFamily=new FontFamily("Noto Serif SC, Microsoft YaHei UI");
        panel.Children.Add(title);
        if(picture!=null)
        {
            var photo=Photo(picture);
            photo.MaxHeight=500;
            photo.Margin=new Thickness(0,10,0,14);
            panel.Children.Add(photo);
        }
        else panel.Children.Add(Copy("本机暂无可核验的图例，请从下方出处查看。",15,Accent));
        panel.Children.Add(ArticleText($"{work.Name}    /    {work.Author}    {work.Year}     {work.Url}",false));
        panel.Children.Add(ArticleText(work.Note,false));
        var tip=Copy(work.Tip,17,Accent,true);
        tip.LineHeight=28;
        panel.Children.Add(tip);
        return new ScrollViewer {Content=panel,Background=Ivory,HorizontalContentAlignment=HorizontalAlignment.Stretch,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    }
}
