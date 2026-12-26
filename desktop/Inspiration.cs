using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Input;

namespace DesignAtlas;

public partial class MainWindow
{
    private FrameworkElement Inspiration(Study work)
    {
        bool mem=work.Category==1, demo=work.Number==1;
        var paper=Surface.Solid(mem?"#E1C6F6":"#EEECE4");
        var art=new Canvas{Width=1240,Height=746,Background=Brushes.Transparent,ClipToBounds=true};
        T Put<T>(T element,double left,double top) where T:FrameworkElement
        {
            Canvas.SetLeft(element,left);
            Canvas.SetTop(element,top);
            art.Children.Add(element);
            return element;
        }
        TextBlock Type(string text,double x,double y,double width,double size,bool bold=false)
        {
            var t=Copy(text,size,null,bold);
            t.Width=width;
            return Put(t,x,y);
        }
        var host=new Grid{Background=paper,ClipToBounds=true};
        if(mem)
        {
            host.Children.Add(new Ellipse{Width=370,Height=370,Fill=Surface.Solid("#F56C5E"),
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,
                Margin=new Thickness(0,-185,-185,0)});
            var stripes=new Canvas { Width=150,Height=104,HorizontalAlignment=HorizontalAlignment.Left,
                VerticalAlignment=VerticalAlignment.Bottom };
            for(int i=0;i<5;i++)
            {
                var stripe=new Rectangle{Width=22,Height=170,Fill=Charcoal,RenderTransform=new RotateTransform(36)};
                Canvas.SetLeft(stripe,i*42);
                Canvas.SetTop(stripe,i*24);
                stripes.Children.Add(stripe);
            }
            host.Children.Add(stripes);
        }
        var prefix=mem?"MEMPHIS":"SWISS STYLE";
        Type($"{prefix}     /     {work.Number:00}   —   12",56,40,530,20,true);
        var title=Type(work.Name,mem?37:48,mem?63:88,demo && mem?825:540,
            demo && mem?166:Math.Min(89,810d/Math.Max(work.Name.Length,1)),true);
        title.FontFamily=new FontFamily(mem?"Arial Black":"Arial");
        title.Foreground=mem?Brushes.Black:Accent;
        title.TextWrapping=TextWrapping.NoWrap;
        var text=new FormattedText(work.Name,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
            new Typeface(title.FontFamily,title.FontStyle,title.FontWeight,title.FontStretch),
            title.FontSize,title.Foreground,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if(text.Width>title.Width) title.FontSize*=(title.Width-5)/text.Width;
        Type(work.Author+"      "+work.Year,57,demo && mem?272:220,500,21,true);
        string prompt = demo ? mem?"把斜板摆正，\n它还像个人吗？":"拿走最小的圆，\n视线停在哪里？" : work.Title;
        var question=Type(prompt,53,demo?331:286,467,demo?44:34,true);
        question.LineHeight=demo?58:45;
        var image=Photo(work.Picture!);
        image.Width=mem?500:445;
        image.Height=mem?500:618;
        Put(image,mem?625:680,mem?75:18);
        image.ToolTip=work.Url;
        var note=Type(work.Note,57,demo?474:399,435,20);
        note.LineHeight=32;
        var tag=Type("原作图例",785,636,415,14);
        tag.TextAlignment=TextAlignment.Right;
        tag.ToolTip=work.Url;
        if(demo)
        {
            var model=Put(new Image{Width=mem?718:467,Height=mem?600:612,Stretch=Stretch.Uniform},
                mem?493:657,mem?18:17);
            var controls=Put(new StackPanel(),56,472);
            var instruction=Copy(mem?"斜板角度":"最小圆的大小",17,null,true);
            controls.Children.Add(instruction);
            var slider=new Slider{Style=(Style)FindResource("StudySlider"),Minimum=0,Maximum=100,Value=100,Width=310,Height=32,
                SmallChange=5,LargeChange=20,IsMoveToPointEnabled=true};
            var reset=Control("复原",()=>slider.Value=100);
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            row.Children.Add(slider);
            reset.Margin=new Thickness(16,0,0,0);
            row.Children.Add(reset);
            controls.Children.Add(row);
            void Draw() => model.Source=mem?Bookcase(slider.Value/100):Circles(slider.Value/100);
            slider.ValueChanged+=(_,_)=>Draw();
            Draw();
            bool original=false;
            void Toggle()
            {
                Transition(0);
                if(mem) title.FontSize=original?129:166;
                image.Visibility=note.Visibility=original?Visibility.Visible:Visibility.Collapsed;
                controls.Visibility=model.Visibility=original?Visibility.Collapsed:Visibility.Visible;
                tag.Text=original?"原作图例":"构成演绎    /    可拖动滑块";
            }
            image.Visibility=note.Visibility=Visibility.Collapsed;
            tag.Text="构成演绎    /    可拖动滑块";
            var toggle=Put(Control("看原作"),56,597);
            toggle.Click+=(_,_)=>{ original=!original;Toggle();toggle.Content=original?"试一试":"看原作";};
        }
        else
        {
            var tip=Type(work.Tip,57,545,453,17);
            tip.Foreground=Accent;
            tip.LineHeight=26;
        }
        var actions=Put(new StackPanel{Orientation=Orientation.Horizontal},354,674);
        actions.Children.Add(Control(origin=="收藏"?"回收藏":"看图谱",ReturnToIndex));
        actions.Children.Add(Bookmark(work));
        actions.Children.Add(Control("放到工作台",()=>BringToBoard(work.Picture!,work.Name),true));
        var prev=Put(Control("←  上一件",()=>Turn(-1)),955,674);
        var next=Put(Control("下一件  →",()=>Turn(1)),1075,674);
        prev.IsEnabled=current>0 && library.Works[current-1].Category==work.Category;
        next.IsEnabled=current<library.Works.Count-1 && library.Works[current+1].Category==work.Category;
        host.Children.Add(new Viewbox{Child=art,Stretch=Stretch.Uniform});
        return host;
    }
    private static DrawingImage Circles(double ratio)
    {
        var picture=new DrawingGroup();
        using(var dc=picture.Open())
        {
            var frame=new Rect(0,0,360,509);
            dc.PushClip(new RectangleGeometry(frame));
            dc.DrawRectangle(Surface.Solid("#CACBCA"),null,frame);
            foreach(var (x,y,r) in new[]{(350,0,246d),(103,251,99d),(201,352,38d),(240,316,16*ratio)})
                dc.DrawEllipse(Brushes.Black,null,new Point(x,y),r,r);
            for(int i=0;i<3;i++)
                for(int j=0;j<10;j++)
                    dc.DrawRectangle(Charcoal,null,new Rect(10+i*113,413+j*7,96-(j*17+i*5)%40,3));
            dc.Pop();
        }
        return new DrawingImage(picture);
    }
    private static DrawingImage Bookcase(double tilt)
    {
        var picture=new DrawingGroup();
        using(var dc=picture.Open())
        {
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,700,600));
            void Bar(double x,double y,double w,double h,string hex,double rotate=0)
            {
                var color=(Color)ColorConverter.ConvertFromString(hex);
                var dark=Color.Multiply(color,.64f);
                dark.A=255;
                dc.PushTransform(new RotateTransform(rotate,x+w/2,y+h/2));
                dc.DrawRectangle(new SolidColorBrush(dark),null,new Rect(x+3,y+5,w,h));
                dc.DrawRectangle(new LinearGradientBrush(Colors.White,color,90){GradientStops=
                    new GradientStopCollection{new(Colors.White,0),new(color,.12),new(color,.87),new(dark,1)}},
                    null,new Rect(x,y,w,h));
                dc.Pop();
            }
            dc.DrawEllipse(new RadialGradientBrush(SurfaceColor("#6D463958"),Colors.Transparent),
                null,new Point(352,557),289,27);
            Bar(283,366,134,152,"#E9D6BB");
            Bar(295,379,110,57,"#E84B22");
            Bar(295,439,110,57,"#BB1627");
            Bar(336,397,28,11,"#DE521F");
            Bar(336,456,28,11,"#F59216");
            Bar(341,278,18,91,"#65ADBC");
            foreach(int side in new[]{-1,1})
            {
                double angle=tilt*30;
                double sin=Math.Sin(angle*Math.PI/180);
                double cos=Math.Cos(angle*Math.PI/180);
                Bar(350+side*156-11,382,22,165,"#272327",side*angle);
                Bar(350+side*246-11,354,22,107,"#EC7224",side*angle);
                Bar(350+side*206-68,406,136,19,"#1455AC",side*angle);
                Bar(350+side*160-12,265,24,148,"#E54720",-side*angle);
                Bar(350+side*60-12,111,24,173,"#F3DDC5",side*angle);
                Bar(350+side*(150+80*sin)-12,271-80*cos-80,24,160,"#F7D241",side*angle);
                Bar(350+side*58-9,74,18,63,"#79C3CC");
            }
            Bar(341,63,18,78,"#343326");
            Bar(54,268,592,20,"#8DBB23");
            Bar(232,122,236,19,"#F6CF30");
            Bar(247,360,206,20,"#F5D8BE");
            Bar(304,8,12,86,"#FCE9CD");Bar(384,8,12,86,"#FCE9CD");
            Bar(304,6,92,12,"#FFF0DB");Bar(304,85,92,12,"#FFF0DB");
            Bar(229,514,242,43,"#F7EEE6");
            var random=new Random(81);
            for(int i=0;i<840;i++)
                dc.DrawRectangle(Charcoal,null,new Rect(231+random.Next(236),518+random.Next(35),random.Next(1,5),random.Next(1,4)));
        }
        return new DrawingImage(picture);
    }
    private static Color SurfaceColor(string hex)=>(Color)ColorConverter.ConvertFromString(hex);
}
