using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DesignAtlas;
public partial class MainWindow
{
    private static FrameworkElement IssueArt(string layout,Brush accent)
    {
        var drawing=new DrawingGroup();
        using(var g=drawing.Open())
        {
            var black=Surface.Solid("#16161A");
            g.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,174,126));
            g.PushClip(new RectangleGeometry(new Rect(0,0,174,126)));
            void Dot(double x,double y,double r,Brush b)=>g.DrawEllipse(b,null,new Point(x,y),r,r);
            void Line(double x,double y,double a,double b,Brush ink,double weight)=>g.DrawLine(new Pen(ink,weight),new Point(x,y),new Point(a,b));
            if(layout=="swiss")
            {
                Dot(14,-5,90,black);Dot(114,86,43,black);Dot(149,34,15,Brushes.White);Dot(171,53,5,black);
            }
            else if(layout=="memphis")
            {
                Line(15,136,76,-12,black,24); Line(22,130,83,-18,Surface.Solid("#29A6AA"),17);
                Line(60,0,130,120,black,21);Line(63,-5,133,115,Surface.Solid("#FE7062"),16);
                Dot(34,65,24,Surface.Solid("#2448C1"));
                Line(-4,83,166,83,black,9);Line(63,117,162,117,Brushes.White,15);
                for(int i=0;i<5;i++) for(int j=0;j<3;j++)Dot(120+i*10,17+j*10,2.5,black);
            }
            else if(layout=="radial")
            {
                for(int i=0;i<8;i++)
                {
                    g.PushTransform(new RotateTransform(45*i,79,63));
                    g.DrawRoundedRectangle(i==1?accent:Surface.Solid("#3A5367"),null,new Rect(65,3,28,17),8,8);
                    g.Pop();
                }
                g.DrawEllipse(null,new Pen(accent,1.7),new Point(79,63),31,31);
                Dot(79,63,4,accent);
            }
            else if(layout=="contrast")
            {
                for(int i=-4;i<7;i++)
                    Line(i*26,135,i*26+58,-9,accent,i%3==0?18:i%3==1?5:11);
                g.DrawRectangle(Brushes.White,null,new Rect(80,57,94,12));
            }
            else if(layout=="panels")
            {
                for(int i=0;i<20;i++) Line(9*i,22,9*i,i%5==0?13:18,Brushes.Gray,1);
                string[] colors=["#576473","#ABA9BD","#495B80","#7298B1","#5B7D81","#A5B877"];
                for(int i=0;i<3;i++){
                    double x=58+i*31;
                    Line(0,42+27*i,x,42+27*i,Surface.Solid(colors[2*i]),21);
                    Line(x+4,42+27*i,165,42+27*i,Surface.Solid(colors[2*i+1]),21);
                }
                Line(86,13,86,117,accent,3);Dot(86,14,6,accent);
            }
            else
            {
                for(int i=0;i<4;i++)
                {
                    var ink=accent.Clone();
                    ink.Opacity=.25+i*.24;
                    g.DrawRectangle(ink,null,new Rect(14+i*36,23,30,80));
                }
            }
            g.Pop();
        }
        drawing.Freeze();
        return new Border{Width=174,ClipToBounds=true,Background=new DrawingBrush(drawing){Stretch=Stretch.UniformToFill,AlignmentX=AlignmentX.Center}};
    }
}
