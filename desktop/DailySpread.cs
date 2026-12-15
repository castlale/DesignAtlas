using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace DesignAtlas;

public partial class MainWindow
{
    private FrameworkElement DailySpread(DailyIssue issue,DailyArt[] images,TextBlock heading,List<string> lines)
    {
        var spread=new Grid{Margin=new Thickness(0,8,0,36)};
        spread.ColumnDefinitions.Add(new ColumnDefinition());
        spread.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(0)});
        spread.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
        spread.RowDefinitions.Add(new RowDefinition {Height=GridLength.Auto});
        var plate=new StackPanel();
        var notes=new StackPanel();
        spread.Children.Add(plate);
        spread.Children.Add(notes);
        Grid.SetRow(notes,1);
        heading.Margin=new Thickness(0,0,0,14);
        heading.FontFamily=new FontFamily("Noto Serif SC, Microsoft YaHei UI");
        heading.LineHeight=32;
        notes.Children.Add(heading);
        foreach(var line in lines)
        {
            var paragraph=ArticleText(line,false);
            paragraph.LineHeight=SourceLink.IsMatch(line)?22:27;
            notes.Children.Add(paragraph);
        }

        var image=new Image{Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);
        var view=Control("");
        view.Padding=new Thickness(0);view.Margin=new Thickness(0);
        view.Background=Surface.Solid("#EAE6DE");
        view.Cursor=Cursors.Hand;
        view.Content=image;
        view.ToolTip="查看完整图例";
        view.IsEnabled=false;
        plate.Children.Add(view);
        var tools=new DockPanel{Margin=new Thickness(0,10,0,0)};
        plate.Children.Add(tools);
        var caption=Copy("正在核对图例…",13,Brushes.DimGray);
        caption.Margin=new Thickness(0);
        caption.VerticalAlignment=VerticalAlignment.Center;
        int selected=0;
        int generation=0;
        Picture? picture=null;
        var add=Control("放到工作台",()=>
        {
            if(picture!=null) BringToBoard(picture,images[selected].Caption);
        });
        add.IsEnabled=false;
        add.Background=Forest;
        add.HorizontalAlignment=HorizontalAlignment.Left;
        add.Padding=new Thickness(13,7,13,7);
        add.Margin=new Thickness(0,4,0,0);
        notes.Children.Add(add);
        var count=Copy("",13,Forest,true);
        count.VerticalAlignment=VerticalAlignment.Center;
        count.Margin=new Thickness(6,0,6,0);
        if(images.Length>1)
        {
            var strip=new StackPanel{Orientation=Orientation.Horizontal};
            DockPanel.SetDock(strip,Dock.Right);
            tools.Children.Add(strip);
            foreach(int delta in new[]{-1,1})
            {
                if(delta>0) strip.Children.Add(count);
                var pick=Control(delta<0?"←":"→",()=>Show((selected+delta+images.Length)%images.Length));
                pick.ToolTip=delta<0?"上一张图例":"下一张图例";
                pick.Background=Forest;
                pick.Margin=new Thickness(0);
                pick.Padding=new Thickness(9,4,9,4);
                strip.Children.Add(pick);
            }
        }
        tools.Children.Add(caption);

        void SizePlate()
        {
            bool wide=spread.ActualWidth>=755;
            double width=wide?Math.Clamp(spread.ActualWidth*.37,304,390):0;
            spread.ColumnDefinitions[1].Width=new GridLength(width);
            Grid.SetColumn(notes,wide?1:0);
            Grid.SetRow(notes,wide?0:1);
            notes.Margin=wide?new Thickness(26,0,0,0):new Thickness(0,18,0,0);
            image.Width=Math.Max(1,spread.ActualWidth-width-2);
            double aspect=picture==null?1.5:(double)picture.PixelWidth/picture.PixelHeight;
            image.Height=Math.Min(Math.Clamp(ActualHeight*(wide?.56:.49),292,570),image.Width/aspect);
        }
        spread.SizeChanged+=(_,_)=>SizePlate();
        async void Show(int n)
        {
            int version=++generation;
            selected=n;
            count.Text=$"{n+1} / {images.Length}";
            picture=null;
            image.Source=null;
            view.IsEnabled=add.IsEnabled=false;
            caption.Text="正在核对图例…";
            var entry=images[n];
            var loaded=await Task.Run(()=>entry.Load(library.ArtRoot,issue));
            if(version!=generation) return;
            if(loaded==null)
            {
                caption.Text="配图缺失或已变更，请从署名处查看来源。";
                view.Visibility=Visibility.Collapsed;
                add.Visibility=Visibility.Collapsed;
                return;
            }
            picture=loaded;
            image.Source=loaded.Bitmap;
            image.ToolTip=entry.Caption+"   ·   点击放大";
            caption.Text=entry.Caption;
            caption.ToolTip=entry.Url;
            SizePlate();
            view.Visibility=add.Visibility=Visibility.Visible;
            view.IsEnabled=add.IsEnabled=true;
        }
        view.Click+=(_,_)=>{
            if(picture==null) return;
            var dialog=new Window {Owner=this,Title=images[selected].Caption,Background=Charcoal,ShowInTaskbar=false,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=ActualWidth,Height=ActualHeight};
            var full=Photo(picture);
            full.Cursor=Cursors.Hand;
            full.ToolTip="单击或按 Esc 返回日稿";
            full.MouseLeftButtonUp+=(_,_)=>dialog.Close();
            dialog.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape)dialog.Close();};
            dialog.Content=full;
            dialog.ShowDialog();
        };
        Show(0);
        return spread;
    }
}
