using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DesignAtlas;

internal sealed partial class Surface
{
    private enum Gesture { None, Pan, Move, Resize, Box, Crop, Adjust, Ring }
    private Gesture gesture;
    private Point start, last, priorCenter;
    private Point fixedCorner;
    private Vector diagonal;
    private Rect? before;
    private Guid[] priorSelection = [];
    private bool editedZoom;
    internal Rect? Region { get; private set; }
    internal bool Dragging => gesture != Gesture.None;
    private bool Shift => Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

    internal void SetTool(Tool mode)
    {
        if (Dragging) Abort();
        Tool = mode;
        Region = null;
        Pair.Clear();
        if (mode == Tool.Compare && Board.Selected.Count == 2) Pair.AddRange(Board.Selected);
        Focus();
        Refresh();
    }
    internal void Accept()
    {
        if(Tool == Tool.Compare && Pair.Count == 2)
        {
            Inspect(Board.Find(Pair[0])!, Board.Find(Pair[1])!);
            return;
        }
        if(Tool != Tool.Crop || Region is not Rect area || Board.Current is not Piece p) return;
        var bounds = Piece.Project(area,p.Frame);
        double w = Math.Clamp(bounds.Width*1.7,180,430);
        double h = w * bounds.Height / bounds.Width;
        if (h>500) { w*=500/h; h=500; }
        var frame = Board.FreeSpace(p.Frame,w,h);
        var piece = p.Detail(area,frame);
        Board.Commit(Board.Items.Append(piece),[piece.Id]);
        SetTool(Tool.Select);
        if (!new Rect(0,0,ActualWidth,Math.Max(1,ActualHeight-74)).Contains(Screen(frame))) Fit();
    }
    internal void Zoom(double factor, Point point)
    {
        if(Dragging) return;
        if (Viewing)
        {
            active = Preview.Count==2 && point.X>ActualWidth/2 ? 1 : 0;
            panes[active].Zoom(factor,point,Anchor(active));
            editedZoom = true;
        }
        else Camera.Zoom(factor, point, Pivot);
        Refresh();
    }
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        Zoom(Math.Pow(1.16,e.Delta/120d),e.GetPosition(this));
        e.Handled = true;
    }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (Dragging) return;
        Focus();
        var point = e.GetPosition(this);
        if(e.ChangedButton == MouseButton.Right)
        {
            if(Viewing || Tool != Tool.Select) Escape();
            else Menu(point);
            return;
        }
        if(e.ChangedButton is not(MouseButton.Left or MouseButton.Middle)) return;
        Begin(point,e.ChangedButton == MouseButton.Middle || Keyboard.IsKeyDown(Key.Space),e.ClickCount==2,Shift);
        if (Dragging) CaptureMouse();
        e.Handled = true;
    }
    internal void Begin(Point point,bool pan=false,bool twice=false,bool shift=false)
    {
        start = last = point;
        priorSelection = Board.Selected.ToArray();
        before = Region;
        if (Viewing || pan || Tool == Tool.Pan)
        {
            if (Viewing)
            {
                active = Preview.Count==2 && point.X>ActualWidth/2 ? 1 : 0;
                if(twice) { ResetPanes(); return; }
            }
            priorCenter = Viewing ? panes[active].Center : Camera.Center;
            gesture = Gesture.Pan;
            Cursor = Cursors.Hand;
            return;
        }
        var hit = Board.Items.LastOrDefault(p => Screen(p.Frame).Contains(point));
        if (Tool == Tool.Select && !shift && !twice && Board.Current is Piece selected)
        {
            var frame = Screen(selected.Frame);
            var handles = new[]{frame.TopLeft,frame.TopRight,frame.BottomLeft,frame.BottomRight};
            int corner = Array.FindIndex(handles,p => (p-point).Length < 8);
            if(corner>=0)
            {
                fixedCorner=handles[3-corner];
                diagonal=handles[corner]-fixedCorner;
                gesture=Gesture.Resize;
                Cursor=corner is 0 or 3 ? Cursors.SizeNWSE : Cursors.SizeNESW;
                return;
            }
        }
        if (Tool == Tool.Compare)
        {
            if (hit != null && !Pair.Remove(hit.Id) && Pair.Count<2) Pair.Add(hit.Id);
        }
        else if (Tool == Tool.Crop && Region is Rect region && Board.Current is Piece current)
        {
            var box = Piece.Project(region,Screen(current.Frame));
            var corners = new[]{box.TopLeft,box.TopRight,box.BottomLeft,box.BottomRight};
            int i = Array.FindIndex(corners,p => (p-point).Length < 10);
            if(i>=0) { start = corners[3-i]; gesture = Gesture.Crop; }
            else if(box.Contains(point)) gesture = Gesture.Adjust;
            else if(Screen(current.Frame).Contains(point)) gesture = Gesture.Crop;
        }
        else if (Tool is Tool.Crop or Tool.Ring)
        {
            if(hit == null) return;
            Board.Select(hit.Id);
            gesture = Tool == Tool.Ring ? Gesture.Ring : Gesture.Crop;
        }
        else if(hit == null)
        {
            if(!shift) Board.Select();
            gesture = Gesture.Box;
        }
        else if(shift)
        {
            if(!Board.Selected.Remove(hit.Id)) Board.Selected.Add(hit.Id);
        }
        else
        {
            if(!Board.Selected.Contains(hit.Id) || twice) Board.Select(hit.Id);
            if(twice) { Inspect(hit); return; }
            gesture = Gesture.Move;
        }
        Refresh();
    }
    private bool Moved(Point point) => Math.Abs(point.X-start.X) >= SystemParameters.MinimumHorizontalDragDistance ||
                                       Math.Abs(point.Y-start.Y) >= SystemParameters.MinimumVerticalDragDistance;
    private Rect ResizedFrame()
    {
        double factor = 1 + (last-start)*diagonal / diagonal.LengthSquared;
        return new Rect(fixedCorner,fixedCorner + diagonal*Math.Clamp(factor, .02, 100));
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (Dragging) MoveTo(e.GetPosition(this));
    }
    internal void MoveTo(Point point)
    {
        if (!Dragging) return;
        last = point;
        if (gesture == Gesture.Pan)
        {
            var cam = Viewing ? panes[active] : Camera;
            cam.Center = priorCenter - (point-start)/cam.Scale;
        }
        else if (gesture is Gesture.Crop or Gesture.Adjust && Board.Current is Piece p)
        {
            var frame = Screen(p.Frame);
            if(gesture == Gesture.Adjust && before is Rect prev)
            {
                var delta = point-start;
                Region = new Rect(Math.Clamp(prev.X+delta.X/frame.Width,0,Math.Max(0,1-prev.Width)),
                    Math.Clamp(prev.Y+delta.Y/frame.Height,0,Math.Max(0,1-prev.Height)),prev.Width,prev.Height);
            }
            else
            {
                var rect = Rect.Intersect(frame,new Rect(start,last));
                Region = rect.Width>=6 && rect.Height>=6 ? Piece.Relative(rect,frame) : before;
            }
        }
        InvalidateVisual();
    }
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (Dragging && e.ChangedButton is MouseButton.Left or MouseButton.Middle) Finish(e.GetPosition(this));
    }
    internal void Finish(Point point)
    {
        MoveTo(point);
        var ended = gesture;
        gesture = Gesture.None;
        ReleaseMouseCapture();
        if(Moved(point))
        {
            if (ended == Gesture.Resize && Board.Current is Piece selected)
            {
                Rect r = ResizedFrame();
                if (Math.Max(r.Width,r.Height)>=24)
                    Board.Replace(selected with { Frame=new Rect(Camera.ToWorld(r.TopLeft,Pivot),Camera.ToWorld(r.BottomRight,Pivot)) });
            }
            if(ended == Gesture.Move)
            {
                var delta = (point-start)/Camera.Scale;
                Board.Commit(Board.Items.Select(p => Board.Selected.Contains(p.Id)
                    ? p with { Frame = new Rect(p.Frame.TopLeft+delta,p.Frame.Size) } : p));
            }
            if(ended == Gesture.Box)
            {
                var rect = new Rect(start,point);
                foreach(var p in Board.Items)
                    if(Screen(p.Frame).IntersectsWith(rect) && !Board.Selected.Contains(p.Id)) Board.Selected.Add(p.Id);
            }
            if(ended == Gesture.Ring && Board.Current is Piece current)
            {
                var frame = Screen(current.Frame);
                var box = Rect.Intersect(new Rect(start,point),frame);
                if(box.Width>=5 && box.Height>=5)
                {
                    var ring = Piece.Project(Piece.Relative(box,frame),current.Source);
                    Board.Replace(current with {Rings = [..current.Rings, ring]});
                    Tool = Tool.Select;
                }
            }
            if(ended == Gesture.Pan && Viewing) editedZoom = true;
        }
        Refresh();
    }
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        if(Dragging) Abort();
        base.OnLostMouseCapture(e);
    }
    private void Abort()
    {
        if(gesture == Gesture.Pan) (Viewing ? panes[active] : Camera).Center = priorCenter;
        Board.Select(priorSelection);
        Region = before;
        gesture = Gesture.None;
        ReleaseMouseCapture();
        Refresh();
    }
    internal void Escape()
    {
        if(Dragging) { Abort(); return; }
        if(Viewing)
        {
            if(Whole || editedZoom) { Whole=false; ResetPanes(); }
            else Back();
            return;
        }
        if (Tool == Tool.Select) Board.Select();
        SetTool(Tool.Select);
    }
    internal void Navigate(Key key, bool extend)
    {
        var delta = key switch { Key.Left => new Vector(-1,0), Key.Right => new Vector(1,0),
            Key.Up => new Vector(0,-1), _ => new Vector(0,1) };
        if(Viewing)
        {
            if(Preview.Count==2 && delta.X!=0) active = delta.X<0 ? 0 : 1;
            else { panes[active].Center += delta*35 / panes[active].Scale; editedZoom = true; }
        }
        else if(Tool == Tool.Crop && Board.Current != null)
        {
            var r = Region ?? new Rect(.2,.2,.6,.6);
            if(extend)
            {
                r.Width = Math.Clamp(r.Width+delta.X*.01,.001,Math.Max(.001,1-r.X));
                r.Height = Math.Clamp(r.Height+delta.Y*.01,.001,Math.Max(.001,1-r.Y));
            }
            else r.Location = new Point(Math.Clamp(r.X+delta.X*.01,0,Math.Max(0,1-r.Width)),Math.Clamp(r.Y+delta.Y*.01,0,Math.Max(0,1-r.Height)));
            Region = r;
        }
        else if(Tool==Tool.Select)
        {
            var current = Board.Find(Board.Selected.LastOrDefault());
            Point Mid(Piece p) => p.Frame.TopLeft + new Vector(p.Frame.Width/2,p.Frame.Height/2);
            var next = current == null ? Board.Items.FirstOrDefault() : Board.Items
               .Where(p => (Mid(p)-Mid(current))*delta > 0)
               .OrderBy(p => (Mid(p)-Mid(current)).Length).FirstOrDefault();
            if(next!=null)
            {
                if(!extend) Board.Select();
                if(!Board.Selected.Contains(next.Id)) Board.Selected.Add(next.Id);
                if(!new Rect(RenderSize).Contains(Camera.ToScreen(Mid(next),Pivot))) Camera.Center = Mid(next);
            }
        }
        Refresh();
    }
    private void Menu(Point at)
    {
        var items = Board.Items.Where(p => Screen(p.Frame).Contains(at)).Reverse().ToArray();
        if(items.Length == 0) return;
        if(!Board.Selected.Contains(items[0].Id)) Board.Select(items[0].Id);
        var menu = new ContextMenu();
        void Entry(string label,Action run)
        {
            var item = new MenuItem{ Header=label };
            item.Click += (_,_) => run();
            menu.Items.Add(item);
        }
        if(Board.Current != null)
        {
            if(Board.Current.Image.Missing) Entry("重新关联原图…",()=>Request?.Invoke("relink"));
            Entry("查看作品",()=>Request?.Invoke("focus"));
            Entry("添加或编辑批注",()=>Request?.Invoke("note"));
            Entry("取局部",()=>SetTool(Tool.Crop));
            Entry("圈注",()=>SetTool(Tool.Ring));
        }
        foreach(var other in items.Skip(1))
            Entry("选择下方 · "+other.Title,()=>{ Board.Select(other.Id); Refresh(); });
        Entry("移至顶层",()=>Request?.Invoke("top"));
        Entry("移至底层",()=>Request?.Invoke("bottom"));
        Entry("从画布移除（含附属批注）",()=>Request?.Invoke("delete"));
        menu.IsOpen = true;
        Refresh();
    }
}
