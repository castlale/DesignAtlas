using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace DesignAtlas;

public partial class MainWindow
{
    private static (Brush Paper,Brush Ink,Brush Accent) EditionColors(string layout)=> layout switch
    {
        "contrast" => (Surface.Solid("#111410"),Surface.Solid("#F1F3EF"),Surface.Solid("#B7FC1F")),
        "radial" => (Surface.Solid("#102033"),Surface.Solid("#FAEEE0"),Surface.Solid("#FFBF34")),
        "panels" => (Surface.Solid("#191A1E"),Surface.Solid("#EEEFF2"),Surface.Solid("#FF887A")),
        _ => (Forest,Ivory,Surface.Solid("#FFBE86"))
    };

    // The detail is a viewport. The board, source viewer and stored JPEG always use the full frame.
    private static FrameworkElement StudyImage(Picture picture,Topic topic,Study work)
    {
        if(!topic.Details.TryGetValue(work.Id,out var box)) return Photo(picture);
        var fill=new ImageBrush(picture.Bitmap){Viewbox=box,ViewboxUnits=BrushMappingMode.RelativeToBoundingBox};
        return new Viewbox{Child=new Rectangle{Width=picture.PixelWidth*box.Width,Height=picture.PixelHeight*box.Height,Fill=fill}};
    }

    private FrameworkElement EditionSpread(Topic topic,Study work,Picture picture)
    {
        var (paper,ink,accent)=EditionColors(topic.Layout);
        bool signal=topic.Layout=="contrast", orbit=topic.Layout=="radial",studio=topic.Layout=="panels";
        var art=new Canvas{Width=1240,Height=746,ClipToBounds=true};
        T Place<T>(T element,double x,double y) where T:FrameworkElement
        {
            Canvas.SetLeft(element,x); Canvas.SetTop(element,y); art.Children.Add(element);return element;
        }
        TextBlock Type(string s,double x,double y,double w,double size,Brush color,bool bold=false)
        {
            var block=Copy(s,size,color,bold);
            block.Width=w;
            block.LineHeight=size*1.48;
            return Place(block,x,y);
        }
        var host=new Grid{Background=paper};
        var page=new Viewbox{Child=art};
        host.Children.Add(page);
        if(signal)
        {
            Place(new Rectangle{Width=376,Height=84,Fill=accent},0,20);
            for(int i=0;i<12;i++) Place(new Rectangle{Width=2+i%3,Height=26,Fill=accent},390+i*6,49);
        }
        if(orbit)
        {
            Place(new Rectangle{Width=368,Height=496,RadiusX=12,RadiusY=12,Fill=ink},833,133);
            int i=0;
            foreach(var hex in new[]{"#7AD7DF","#80C797","#FFE477","#FA9161","#EF6154"})
                Place(new Rectangle{Width=10,Height=140,Fill=Surface.Solid(hex),RenderTransform=new RotateTransform(24)},650+14*i++,-26);
        }
        if(studio)
        {
            Place(new Rectangle{Width=1240,Height=116,Fill=Surface.Solid("#28292E")},0,0);
            Place(new Rectangle{Width=116,Height=4,Fill=accent},40,112);
        }
        var mast=Type(signal?topic.Title.ToUpperInvariant():topic.Title,38,37,595,
            signal?Math.Min(46,360d/topic.Title.Length):Math.Min(orbit?48:43,550d/topic.Title.Length),signal?paper:ink,true);
        mast.FontFamily=new FontFamily(signal?"Arial Black":orbit?"Arial":"Segoe UI");
        Type($"{topic.Code}    /    {work.Number:00}   —   {topic.Works.Count:00}",925,44,270,22,accent,true).TextAlignment=TextAlignment.Right;
        double tx=orbit?855:40, px=orbit?40:424;
        var textInk=orbit?paper:ink;
        var detailInk=orbit?Surface.Solid("#7A3C12"):accent;
        Type(work.Name,tx,149,324,18,detailInk,true);
        var question=work.Title;
        if(question.Length>=10 && question.IndexOf('，') is int comma && comma is >1 and <9)
            question=question.Insert(comma+1,"\n");
        var title=Type(question,tx-2,202,328,work.Title.Length>9?30:35,textInk,true);
        title.FontFamily=new FontFamily(orbit?"Noto Serif SC, Microsoft YaHei UI":"Microsoft YaHei UI");
        Type(work.Note,tx,307,326,18,textInk);
        if(work.Note.Length<=108 && topic.Palette.Count>0)
        {
            double w=320d/topic.Palette.Count;
            Type("本期取色   /   位置见全文",tx,480,320,13,detailInk,true);
            for(int i=0;i<topic.Palette.Count;i++)
            {
                string hex=topic.Palette[i];
                Place(new Rectangle{Fill=Surface.Solid(hex),Width=w-5,Height=16,Stroke=Surface.Solid("#55787878")},tx+i*w,506);
                var swatch=Type(hex,tx+i*w,526,w,14,textInk);
                swatch.FontFamily=new FontFamily("Consolas");
            }
        }
        var source=ArticleText(work.Url,false);
        foreach(var link in source.Inlines.OfType<System.Windows.Documents.Hyperlink>()) link.Foreground=detailInk;
        Place(source,tx,587);
        Type(work.Author+"   /   "+work.Year,tx,558,325,14,textInk);
        var viewport=Place(new Grid{Width=776,Height=436,Background=Surface.Solid("#090A0C")},px,133);
        var original=StudyImage(picture,topic,work);
        viewport.Children.Add(original);
        var caption=Type(topic.Details.ContainsKey(work.Id)?"局部研读   /   同一原图":"界面图例",px,584,350,15,accent,true);
        var zoom=Place(Control("放大原图"),px+662,580);
        zoom.Click+=(_,_)=>{
            var image=Photo(work.Photo(4096)??picture);
            if(image.Source is not System.Windows.Media.Imaging.BitmapSource bitmap) return;
            var viewer=new ScrollViewer{Content=image,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalContentAlignment=HorizontalAlignment.Stretch,
                VerticalContentAlignment=VerticalAlignment.Stretch};
            var layer=new DockPanel{Background=Brushes.Black};
            var strip=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(12)};
            var scale=Control("实际像素");
            scale.Click+=(_,_)=>{
                bool fit=double.IsNaN(image.Width);
                var dpi=VisualTreeHelper.GetDpi(host);
                image.Width=fit?bitmap.PixelWidth/dpi.DpiScaleX:double.NaN;
                image.Height=fit?bitmap.PixelHeight/dpi.DpiScaleY:double.NaN;
                viewer.HorizontalScrollBarVisibility=viewer.VerticalScrollBarVisibility=fit?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled;
                scale.Content=fit?"适应窗口":"实际像素";
            };
            strip.Children.Add(Control("回到研读",()=>{host.Children.Remove(layer);page.Visibility=Visibility.Visible;Reader.Focus();}));
            strip.Children.Add(scale);
            DockPanel.SetDock(strip,Dock.Top);layer.Children.Add(strip);layer.Children.Add(viewer);
            page.Visibility=Visibility.Collapsed;host.Children.Add(layer);
        };
        if(work.Number==1 && (signal || orbit || studio))
        {
            var demo=new Canvas{Width=776,Height=436,Background=Surface.Solid("#22262C"),ClipToBounds=true};
            viewport.Children.Add(demo);
            var adjust=Place(new StackPanel{Orientation=Orientation.Horizontal},px,576);
            var label=Copy(signal?"亮色面积":orbit?"轮盘半径":"面板明差",16,ink,true);
            label.Margin=new Thickness(0,10,14,0);
            adjust.Children.Add(label);
            var slider=new Slider{Style=(Style)FindResource("StudySlider"),Minimum=0,Maximum=100,Value=72,Width=200,
                Height=32,IsMoveToPointEnabled=true,SmallChange=5};
            adjust.Children.Add(slider);
            adjust.Children.Add(Control("复原",()=>slider.Value=72));
            var toggle=Place(Control("试一试"),px+548,580);
            toggle.Background=accent;
            toggle.Foreground=paper;
            void Draw()=>DrawExperiment(demo,topic.Layout,slider.Value/100,accent);
            slider.ValueChanged+=(_,_)=>Draw();
            demo.Visibility=adjust.Visibility=Visibility.Collapsed;
            toggle.Click+=(_,_)=>{
                var show=demo.Visibility!=Visibility.Visible;
                demo.Visibility=adjust.Visibility=show?Visibility.Visible:Visibility.Collapsed;
                original.Visibility=caption.Visibility=show?Visibility.Collapsed:Visibility.Visible;
                toggle.Content=show?"看原作":"试一试";
                if(show) Draw();
            };
        }
        Type(work.Tip,40,646,630,18,accent,true);
        var nav=Place(new StackPanel{Orientation=Orientation.Horizontal},673,652);
        nav.Children.Add(Control(origin=="收藏"?"回收藏":"看图谱",ReturnToIndex));
        nav.Children.Add(Bookmark(work));
        nav.Children.Add(Control("放到工作台",()=>BringToBoard(picture,work.Name),true));
        var prev=Control("←  上一件",()=>Turn(-1));
        var next=Control("下一件  →",()=>Turn(1));
        prev.IsEnabled=work.Number>1;
        next.IsEnabled=work.Number<topic.Works.Count;
        nav.Children.Add(prev);nav.Children.Add(next);
        return host;
    }

    private static void DrawExperiment(Canvas demo,string layout,double value,Brush accent)
    {
        demo.Children.Clear();
        void Add(FrameworkElement item,double x,double y)
        {
            Canvas.SetLeft(item,x);Canvas.SetTop(item,y);demo.Children.Add(item);
        }
        void Box(double x,double y,double w,double h,Brush color)=>Add(new Rectangle{Width=w,Height=h,Fill=color},x,y);
        void Text(string s,double x,double y,double size,Brush? color=null)=>Add(Copy(s,size,color??Ivory,true),x,y);
        Text("中文试排    /    校园影像志",30,22,19);
        if(layout=="contrast")
        {
            Text("选择封面",34,94,44);
            Text("当前    02",38,174,21,accent);
            int i=0;
            foreach(var name in new[]{"清晨的操场","礼堂灯亮以后","雨里的教学楼","回宿舍的路"})
            {
                int y=70+i*84;
                Box(297,y,440,72,i==1?Ivory:Charcoal);
                Box(297,y,i==1?10:value*440,72,accent);
                Text($"{i+1:00}      {name}",323,y+18,23,i==1?Charcoal:Ivory);
                if(i!=1) Add(new Border{Width=value*440,Height=72,ClipToBounds=true,
                    Child=new Canvas{Children={new TextBlock{Text=$"{i+1:00}      {name}",Margin=new Thickness(26,18,0,0),
                        FontSize=23,FontWeight=FontWeights.Bold,Foreground=Charcoal}}}},297,y);
                if(i==1) Text("◆",678,y+18,23,Charcoal);
                i++;
            }
        }
        else if(layout=="radial")
        {
            var radius=45+value*117;
            Add(new Ellipse{Stroke=Ivory,StrokeThickness=1,Width=radius*2,Height=radius*2},388-radius,224-radius);
            Text("选片",362,204,24);
            int i=0;
            foreach(var name in new[]{"收藏","比较","放大","批注","移出","标星","分享","归档"})
            {
                double a=i*Math.PI/4;
                double x=388+radius*Math.Sin(a),y=224-radius*Math.Cos(a);
                Add(new Border{Width=78,Height=43,CornerRadius=new CornerRadius(22),Background=i==1?accent:Charcoal,
                    Child=new TextBlock{Text=name,FontSize=18,Foreground=i==1?Charcoal:Ivory,HorizontalAlignment=HorizontalAlignment.Center,
                    VerticalAlignment=VerticalAlignment.Center}},x-39,y-21);
                i++;
            }
        }
        else
        {
            Brush Grey(double amount)
            {
                byte n=(byte)(36+amount*value);
                return new SolidColorBrush(Color.FromRgb(n,n,(byte)(n+4)));
            }
            Box(20,68,736,348,Grey(0));Box(34,88,146,248,Grey(30));Box(584,88,156,248,Grey(30));
            Box(192,88,380,248,Grey(-20));Box(34,348,706,52,Grey(15));
            for(int i=0;i<5;i++)
            {
                Text($"照片   {i+1:00}",52,108+i*43,16,i==2?accent:Ivory);
                Box(600,111+i*43,124,28,Grey(0));Text(new[]{"曝光     +0.3","对比        50","色温     5200","饱和        10","锐化        15"}[i],608,114+i*43,14);
            }
            Text("03",321,127,94);Text("素材              对照              调整             导出",219,362,17);
            Box(415,396,60,4,accent);
        }
    }
}
