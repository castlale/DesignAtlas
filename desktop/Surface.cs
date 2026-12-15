using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace DesignAtlas;

internal sealed partial class Surface : FrameworkElement
{
    internal readonly Workspace Board = new();
    internal readonly Camera Camera = new();
    internal Tool Tool;
    internal readonly List<Guid> Pair = [];
    internal readonly List<Piece> Preview = [];
    internal bool Light;
    internal bool Whole;
    internal bool Viewing => Preview.Count > 0;
    internal Guid? InFlight;
    internal event Action? Changed;
    internal event Action<string>? Request;
    internal event Action<Piece?>? Switching;
    private readonly Camera[] panes = [new(), new()];
    private bool fitOnLoad = true;
    private int active;
    private static readonly Typeface Font = new("Microsoft YaHei UI");
    private static readonly Typeface Bold = new(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Brush Paper = Solid("#ECE8DF"), Ink = Solid("#292624"), Red = Solid("#B33A26"), Coral = Solid("#FF805E"), Dark = Solid("#242220");
    private static readonly Brush GridBrush = MakeGrid();
    private static readonly Brush Shade = Solid("#880F1013"), Shadow = Solid("#23000000");
    private static readonly Pen Edge = new(Red, 1.7);
    internal static Brush Solid(string color)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        b.Freeze();
        return b;
    }
    private static Brush MakeGrid()
    {
        var dots = new DrawingBrush(new GeometryDrawing(Solid("#D1CABF"), null, new EllipseGeometry(new Point(11,11),.85,.85)))
        {
            ViewportUnits = BrushMappingMode.Absolute, ViewboxUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0,0,22,22), Viewport = new Rect(0,0,22,22), TileMode = TileMode.Tile
        };
        dots.Freeze();
        return dots;
    }
    internal Point Pivot => new(ActualWidth / 2, (ActualHeight - 54) / 2);
    internal Rect Screen(Rect r) => new(Camera.ToScreen(r.TopLeft, Pivot), Camera.ToScreen(r.BottomRight, Pivot));
    private Rect Panel(int index)
    {
        double width = ActualWidth / Preview.Count;
        return new Rect(index * width + 15, 14, Math.Max(1,width - 30), Math.Max(1,ActualHeight - 128));
    }
    private Point Anchor(int index)
    {
        var rect = Panel(index);
        return rect.TopLeft + new Vector(rect.Width/2,rect.Height/2);
    }
    private Rect PaneImage(int i)
    {
        var picture = Preview[i];
        var bounds = new Rect(0,0,picture.Image.PixelWidth,picture.Image.PixelHeight);
        return new(panes[i].ToScreen(bounds.TopLeft, Anchor(i)), panes[i].ToScreen(bounds.BottomRight, Anchor(i)));
    }
    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        if (fitOnLoad && ActualWidth > 0 && ActualHeight > 0 && Board.Items.Count > 0)
        {
            fitOnLoad = false;
            Fit();
        }
        if (Viewing) ResetPanes();
    }
    internal void Fit(bool selected = false)
    {
        var range = Rect.Empty;
        foreach (var p in Board.Items)
            if (!selected || Board.Selected.Contains(p.Id)) range.Union(p.Frame);
        if (!range.IsEmpty) Camera.Fit(range, new Size(Math.Max(1,ActualWidth - 120),Math.Max(1,ActualHeight - 191)));
        Refresh();
    }
    internal void Inspect(params Piece[] pieces)
    {
        Switching?.Invoke(pieces.Length==1 ? pieces[0] : null);
        Preview.Clear();
        Preview.AddRange(pieces);
        active = 0;
        Whole = false;
        ResetPanes();
    }
    internal void ResetPanes()
    {
        editedZoom = false;
        for(int i=0;i<Preview.Count;i++)
        {
            Piece item = Preview[i];
            var pixels = new Rect(0,0,item.Image.PixelWidth,item.Image.PixelHeight);
            panes[i].Fit(Piece.Project(Whole ? Piece.Whole : item.Source, pixels), Panel(i).Size);
        }
        Refresh();
    }
    internal void Back()
    {
        Switching?.Invoke(Preview.Count==1 ? Preview[0] : null);
        Preview.Clear();
        Pair.Clear();
        Whole = false;
        active = 0;
        SetTool(Tool.Select);
    }
    internal Rect Position(Piece p) => Viewing ? Piece.Project(p.Source,PaneImage(0)) : Screen(p.Frame);
    internal static DrawingImage Flight(Piece p,Size size)
    {
        var group = new DrawingGroup();
        var frame = new Rect(size);
        using (var dc = group.Open()) Paint(dc,p,Piece.Uncrop(frame,p.Source),frame);
        group.Freeze();
        return new DrawingImage(group);
    }
    internal void Decide(Decision status)
    {
        var ids = Preview.Select(p => p.Id).ToArray();
        Board.Commit(Board.Items.Select(p => ids.Contains(p.Id) ? p with {Status = status} : p));
        Back();
    }
    internal void Refresh()
    {
        InvalidateVisual();
        Changed?.Invoke();
    }
    private void Label(DrawingContext dc, string text, Point point, double size, Brush brush, double width, bool bold = false, bool center = false)
    {
        if(width < 12 || string.IsNullOrWhiteSpace(text)) return;
        var label = new FormattedText(text.ReplaceLineEndings(" "), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            bold ? Bold : Font,size,brush,VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = Math.Min(width,30000), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis,
            TextAlignment = center ? TextAlignment.Center : TextAlignment.Left
        };
        dc.DrawText(label,point);
    }
    protected override void OnRender(DrawingContext dc)
    {
        var window = new Rect(RenderSize);
        dc.DrawRectangle(Viewing && !Light ? Dark : Paper, null, window);
        if(Viewing)
        {
            for(int i=0;i<Preview.Count;i++)
            {
                var p = Preview[i];
                var full = PaneImage(i);
                var area = Panel(i);
                dc.PushClip(new RectangleGeometry(area));
                if (p.Id!=InFlight) Paint(dc,p,full,Whole ? full : Piece.Project(p.Source,full));
                dc.Pop();
                string caption = (p.Image.Missing ? "原图缺失或已更改，请返回画布右键重连    /    " : "") + p.Title + (p.Note.Length > 0 ? "    /    " + p.Note : "");
                Label(dc,caption,new Point(area.Left,area.Bottom+8),15,Light ? Ink : Brushes.WhiteSmoke,area.Width,true,true);
            }
            return;
        }
        dc.DrawRectangle(GridBrush,null,window);
        if(Board.Items.Count == 0)
            Label(dc,"拖入图片开始   /   Ctrl + O",new Point(0,Pivot.Y),22,Ink,ActualWidth,true,true);
        foreach(var p in Board.Items)
        {
            if(p.Id==InFlight) continue;
            Rect frame = Screen(p.Frame);
            bool selected = Board.Selected.Contains(p.Id);
            if(gesture == Gesture.Resize && selected) frame = ResizedFrame();
            if(gesture == Gesture.Move && selected) frame.Offset(last - start);
            if(!frame.IntersectsWith(window)) continue;
            dc.DrawRectangle(Shadow,null,new Rect(frame.X+2,frame.Y+4,frame.Width,frame.Height));
            Paint(dc,p,Piece.Uncrop(frame,p.Source),frame);
            if(p.Image.Missing && frame.Width>60 && frame.Height>24)
                Label(dc,"原图缺失或已更改 · 右键重连",new Point(frame.Left,frame.Top+frame.Height/2-10),14,Red,frame.Width,true,true);
            int order = Pair.IndexOf(p.Id);
            if(frame.Width > 54)
            {
                string tag = p.Status switch { Decision.Keep => "保留", Decision.Reject => "不用", _ => "" };
                double pad = tag.Length > 0 ? 56 : 0;
                Label(dc,p.Title,new Point(frame.Left,frame.Top-32),16,Ink,frame.Width-pad,true);
                if (tag.Length > 0) Label(dc,tag,new Point(frame.Right-44,frame.Top-30),14,
                    p.Status == Decision.Keep ? Solid("#236251") : Red,44,true);
                Label(dc,p.Note,new Point(frame.Left,frame.Bottom+9),14,Red,frame.Width,true);
            }
            if (Tool == Tool.Compare && order >= 0)
            {
                dc.DrawRectangle(null,Edge,frame);
                dc.DrawEllipse(Red,null,new Point(frame.Left+19,frame.Top+19),14,14);
                Label(dc,(order+1).ToString(),new Point(frame.Left+5,frame.Top+9),14,Brushes.White,28,true,true);
            }
            else if(selected && Tool != Tool.Compare)
            {
                if (Tool == Tool.Crop && Region.HasValue)
                {
                    Rect area = Piece.Project(Region.Value,frame);
                    dc.DrawGeometry(Shade,null,new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(frame),new RectangleGeometry(area)));
                    Outline(dc,area);
                }
                else if(Board.Current != null) Outline(dc,frame);
                else dc.DrawRectangle(null,Edge,frame);
            }
        }
        if(gesture == Gesture.Box) dc.DrawRectangle(Shadow,Edge,new Rect(start,last));
        if(gesture == Gesture.Ring && Board.Current is Piece current)
        {
            var ring = Rect.Intersect(Screen(current.Frame),new Rect(start,last));
            if (!ring.IsEmpty) DrawRing(dc,ring);
        }
    }
    private static void Paint(DrawingContext dc,Piece p, Rect full, Rect clip)
    {
        dc.PushClip(new RectangleGeometry(clip));
        if(p.Image.Bitmap is {} bitmap) dc.DrawImage(bitmap,full);
        else dc.DrawRectangle(Paper,new Pen(Red,1),clip);
        foreach(var r in p.Rings) DrawRing(dc,Piece.Project(r,full));
        dc.Pop();
    }
    private static void DrawRing(DrawingContext dc,Rect bounds)
    {
        var ring = new EllipseGeometry(bounds);
        dc.DrawGeometry(null,new Pen(Brushes.White,4.5),ring);
        dc.DrawGeometry(null,new Pen(Red,2.5),ring);
    }
    private static void Outline(DrawingContext dc,Rect r)
    {
        dc.DrawRectangle(null,Edge,r);
        foreach(var corner in new[]{r.TopLeft,r.TopRight,r.BottomLeft,r.BottomRight})
            dc.DrawRectangle(Brushes.White,Edge,new Rect(corner.X-3.5,corner.Y-3.5,7,7));
    }
}
