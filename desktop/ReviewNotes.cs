using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DesignAtlas;

public partial class MainWindow
{
    private static readonly Brush ReviewPaper=Surface.Solid("#282A2D"), ReviewPeach=Surface.Solid("#FFB294");
    private static TextBlock Explanation(string value,double size=15,bool strong=false,Brush? color=null)
    {
        var text=Copy(value,size,color??(strong?Ivory:Surface.Solid("#DFDFDF")),strong);
        text.LineHeight=Math.Ceiling(size*1.58);
        text.Margin=new Thickness(0,0,0,8);
        return text;
    }

    private FrameworkElement ReviewSidebar(ReviewExchange session,ReviewNotes? notes,Grid host,DockPanel layout)
    {
        int index=ActiveIndex;
        var stack=new StackPanel{Margin=new Thickness(22,18,20,12)};
        var sidebar=new ScrollViewer{Background=ReviewPaper,Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        void Resize()=>sidebar.Width=Math.Clamp(host.ActualWidth*.31,304,438);
        host.SizeChanged+=(_,_)=>Resize();
        Resize();
        if(session.Modern && (session.StaleDraft || session.Conflict) && session.CurrentSummary is {} saved)
        {
            stack.Children.Add(Explanation("先核对两处决定",15,true,ReviewPeach));
            stack.Children.Add(Explanation(saved,14));
        }
        if(together && comparison==null)
        {
            var tabs=new WrapPanel{Margin=new Thickness(0,0,0,12)};
            for(int i=0;i<2;i++)
            {
                int slot=i;
                var btn=Control($"看 {(i==0?first:RightIndex)+1:00} 说明",()=>{notesOffset=slot;RenderSection();},slot==notesOffset);
                btn.Padding=new Thickness(10,6,10,6);
                tabs.Children.Add(btn);
            }
            stack.Children.Add(tabs);
        }
        if(!together && session.Round.Variants[index].Pages is {Length:>1} pages)
        {
            var row=new WrapPanel{Margin=new Thickness(0,0,0,8)};
            foreach(var page in pages)
            {
                var b=Control(pageFocus==page.Page?"看整张":$"放大 {page.Page} 页",()=>{
                    pageFocus=pageFocus==page.Page?null:page.Page;
                    RenderSection();
                },pageFocus==page.Page);
                b.Padding=new Thickness(9,5,9,5);b.Margin=new Thickness(0,0,6,4);
                row.Children.Add(b);
            }
            stack.Children.Add(row);
        }
        FeedbackDetails(stack,session,index);
        if(notes==null)return sidebar;
        void Line(string s,double size=15,bool strong=false,Brush? color=null)
            =>stack.Children.Add(Explanation(s,size,strong,color));
        Line($"设计依据　/　{index+1:00}",14,true,ReviewPeach);
        Line(notes.Heading,23,true);
        Line(notes.Reason);
        if(notes.Refs.Length>0)
        {
            Line("借用了什么",17,true);
            for(int i=0;i<notes.Refs.Length;i++)
            {
                int slot=i;
                var source=notes.Refs[i];
                var row=new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(83)});
                row.ColumnDefinitions.Add(new ColumnDefinition());
                var thumb=session.Evidence(source.Image,260);
                if(thumb!=null)
                {
                    var image=Photo(thumb);
                    image.MaxHeight=102;
                    image.Width=72;
                    image.HorizontalAlignment=HorizontalAlignment.Left;
                    row.Children.Add(image);
                }
                else row.Children.Add(Explanation("原图\n不可用",13));
                var detail=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                Grid.SetColumn(detail,1);
                detail.Children.Add(Explanation("图谱  "+source.Id+"    ↗",13,false,ReviewPeach));
                detail.Children.Add(Explanation(source.Name,16,true));
                detail.Children.Add(Explanation(source.Use,14));
                row.Children.Add(detail);
                var open=Control("",()=>OpenReviewSource(session,index,slot,host,layout));
                open.Background=Brushes.Transparent;
                open.Margin=new Thickness(0,0,0,6);
                open.Padding=new Thickness(0,4,0,4);
                open.ToolTip="并排查看原作与本稿";
                open.Content=row;
                open.SizeChanged+=(_,_)=>row.Width=Math.Max(0,open.ActualWidth-4);
                stack.Children.Add(open);
            }
        }
        else Line("本稿未引用图谱作品",14,false,ReviewPeach);
        Line("这一版的取舍",17,true);
        Line(notes.Tradeoff);
        if(notes.Refs.Length>0 || notes.Compare!=null)
        {
            var compare=Control(notes.Refs.Length>0?"对照原作与试排　→":notes.Label??"看对照图",
                ()=>OpenReviewSource(session,index,0,host,layout));
            compare.HorizontalAlignment=HorizontalAlignment.Left;
            compare.Background=Brushes.Transparent;
            compare.Foreground=ReviewPeach;
            compare.Padding=new Thickness(0,6,0,6);
            stack.Children.Add(compare);
        }
        return sidebar;
    }

    private void OpenReviewSource(ReviewExchange session,int index,int slot,Grid host,DockPanel layout)
    {
        var notes=session.Round.Variants[index].Notes!;
        var source=notes.Refs.ElementAtOrDefault(slot);
        var alternate=session.Evidence(notes.Compare,2560);
        var overlay=new DockPanel{Background=Surface.Solid("#202225")};
        var top=new DockPanel{Background=ReviewPaper};
        DockPanel.SetDock(top,Dock.Top);
        overlay.Children.Add(top);
        layout.Visibility=Visibility.Collapsed;
        host.Children.Add(overlay);
        void Close()
        {
            host.Children.Remove(overlay);
            layout.Visibility=Visibility.Visible;
            closeSource=null;
            Reader.Focus();
        }
        closeSource=Close;
        void ActionButton(string label,Action action)
        {
            var button=Control(label,action);
            button.Margin=new Thickness(4,10,14,10);
            DockPanel.SetDock(button,Dock.Right);
            top.Children.Add(button);
        }
        ActionButton("返回选稿　×",Close);
        if(notes.Refs.Length>1) ActionButton("下一件参考　→",()=>{
            Close();
            OpenReviewSource(session,index,(slot+1)%notes.Refs.Length,host,layout);
        });
        var title=Explanation(source==null?"试排对照":$"原作对照　 /　 图谱 {source.Id}",17,true);
        title.Margin=new Thickness(20,15,0,10);
        top.Children.Add(title);
        var pair=new Grid{Margin=new Thickness(22,18,22,16)};
        pair.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(source==null?1:0.8,GridUnitType.Star)});
        pair.ColumnDefinitions.Add(new ColumnDefinition());
        pair.RowDefinitions.Add(new RowDefinition());
        pair.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        overlay.Children.Add(pair);
        void Column(int column,Picture? picture,string name,string description)
        {
            var panel=new DockPanel{Margin=new Thickness(12,0,12,0)};
            Grid.SetColumn(panel,column);pair.Children.Add(panel);
            var caption=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,10,0,8)};
            DockPanel.SetDock(caption,Dock.Bottom);panel.Children.Add(caption);
            caption.Children.Add(Explanation(name,14));
            if(column==0 && source!=null && Uri.TryCreate(source.Url,UriKind.Absolute,out var uri) &&
                uri.Scheme=="https" && !uri.IsLoopback && uri.UserInfo.Length==0)
            {
                var link=Control("原始出处 ↗",()=>{
                    try{Process.Start(new ProcessStartInfo(uri.AbsoluteUri){UseShellExecute=true});}
                    catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                    {MessageBox.Show("无法打开原作出处。","选稿");}
                });
                link.ToolTip=uri.AbsoluteUri;link.Foreground=ReviewPeach;link.Padding=new Thickness(8,1,8,1);
                caption.Children.Add(link);
            }
            if(picture==null) panel.Children.Add(Explanation("图例缺失或校验失败",16,false,ReviewPeach));
            else
            {
                var image=Photo(picture);
                panel.Children.Add(image);
                if(column==1 && source!=null && alternate!=null)
                {
                    var toggle=Control(notes.Label??"看对照图");
                    toggle.Foreground=ReviewPeach;toggle.Padding=new Thickness(8,1,8,1);
                    toggle.Click+=(_,_)=>{
                        bool original=image.Source==picture.Bitmap;
                        image.Source=original?alternate.Bitmap:picture.Bitmap;
                        toggle.Content=original?"恢复试排":notes.Label??"看对照图";
                    };
                    caption.Children.Add(toggle);
                }
            }
            var info=new StackPanel{Margin=new Thickness(14,10,14,4)};
            info.Children.Add(Explanation(column==0?(source==null?"对照图":"看原作"):"看试排",15,true,ReviewPeach));
            info.Children.Add(Explanation(description));
            var scroll=new ScrollViewer{Background=ReviewPaper,Content=info,MaxHeight=165,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalContentAlignment=HorizontalAlignment.Stretch};
            Grid.SetColumn(scroll,column);Grid.SetRow(scroll,1);pair.Children.Add(scroll);
        }
        Column(0,source==null?alternate:session.Evidence(source.Image,2560),
            source==null?notes.Label??"对照图":$"{source.Name}　·　{source.Author}　{source.Year}",source?.Note??notes.Tradeoff);
        Column(1,session.Pictures[index],"本轮试排　/　"+session.Round.Variants[index].Title,source?.Use??notes.Reason);
        Reader.Focus();
    }
}
