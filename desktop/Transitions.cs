using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DesignAtlas;

public partial class MainWindow
{
    // Only the departing frame is rasterized. The destination remains live and interactive.
    internal bool Animations = SystemParameters.ClientAreaAnimation;
    private void StartTransition(Piece? item) => Transition(0,item);
    private void EndTransition()
    {
        Overlay.Children.Clear();
        if(View.InFlight==null) return;
        View.InFlight=null;
        View.InvalidateVisual();
    }

    private void Transition(int direction, Piece? item = null)
    {
        EndTransition();
        if (!Animations || !IsLoaded || ContentArea.ActualWidth < 2) return;
        ContentArea.UpdateLayout();
        Rect Position(Piece p)
        {
            var r=View.Position(p);
            return new Rect(View.TranslatePoint(r.TopLeft,Viewport),r.Size);
        }
        Rect start = item==null ? Rect.Empty : Position(item);
        bool entering = !View.Viewing;
        // The moving image must appear only once, even when its source frame is still fading.
        if(item!=null && start.IntersectsWith(new Rect(ContentArea.RenderSize)) &&
            start.Width<ContentArea.ActualWidth*3 && start.Height<ContentArea.ActualHeight*3)
        {
            View.InFlight=item.Id;
            View.InvalidateVisual();
            ContentArea.UpdateLayout();
        }
        else item=null;
        var size = ContentArea.RenderSize;
        double scale = Math.Min(VisualTreeHelper.GetDpi(this).DpiScaleX, 1800 / size.Width);
        var previous = new RenderTargetBitmap((int)Math.Ceiling(size.Width*scale),
            (int)Math.Ceiling(size.Height*scale),96*scale,96*scale,PixelFormats.Pbgra32);
        previous.Render(ContentArea);
        previous.Freeze();
        var shade = new Image { Width=size.Width, Height=size.Height, Source=previous, Stretch=Stretch.Fill };
        Overlay.Children.Add(shade);
        // Wait for the rail and the image viewport to finish laying out.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (!Overlay.Children.Contains(shade)) return;
            var duration = TimeSpan.FromMilliseconds(item==null ? 210 : 310);
            DoubleAnimation Tween(double from,double to) => new(from,to,duration)
            { EasingFunction=new CubicEase { EasingMode=EasingMode.EaseOut } };
            if (direction!=0)
            {
                var offset = new TranslateTransform();
                shade.RenderTransform = offset;
                offset.BeginAnimation(TranslateTransform.XProperty,Tween(0,-direction*58));
            }
            if (item!=null && entering==View.Viewing)
            {
                var controls=entering ? InspectBar : ToolBar;
                controls.BeginAnimation(OpacityProperty,new DoubleAnimationUsingKeyFrames
                {
                    FillBehavior=FillBehavior.Stop,
                    KeyFrames={
                        new DiscreteDoubleKeyFrame(0,TimeSpan.Zero),
                        new DiscreteDoubleKeyFrame(0,TimeSpan.FromMilliseconds(145)),
                        new LinearDoubleKeyFrame(1,TimeSpan.FromMilliseconds(285))
                    }
                });
                var end=Position(item);
                var viewport=new Rect(size);
                if (start.IntersectsWith(viewport) && end.IntersectsWith(viewport) &&
                    Math.Max(start.Width,end.Width)<size.Width*3 && Math.Max(start.Height,end.Height)<size.Height*3)
                {
                    var zoom=new ScaleTransform();
                    var move=new TranslateTransform();
                    var group=new TransformGroup();
                    group.Children.Add(zoom);
                    group.Children.Add(move);
                    var photo=new Image { Source=Surface.Flight(item,end.Size), Stretch=Stretch.Fill,
                        Width=end.Width,Height=end.Height,RenderTransform=group };
                    Overlay.Children.Add(photo);
                    zoom.BeginAnimation(ScaleTransform.ScaleXProperty,Tween(start.Width/end.Width,1));
                    zoom.BeginAnimation(ScaleTransform.ScaleYProperty,Tween(start.Height/end.Height,1));
                    move.BeginAnimation(TranslateTransform.XProperty,Tween(start.Left,end.Left));
                    move.BeginAnimation(TranslateTransform.YProperty,Tween(start.Top,end.Top));
                }
            }
            var fade=Tween(1,0);
            fade.Completed+=(_,_)=>{if(Overlay.Children.Contains(shade)) EndTransition();};
            shade.BeginAnimation(OpacityProperty,fade);
        });
    }
}
