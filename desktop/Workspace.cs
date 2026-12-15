using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesignAtlas;

internal enum Tool { Select, Pan, Crop, Ring, Compare }
internal enum Decision { Open, Keep, Reject }
internal record ImageRef(string Path,string Hash,int Width,int Height);
internal record Picture(ImageRef File, BitmapSource? Bitmap)
{
    internal int PixelWidth => File.Width;
    internal int PixelHeight => File.Height;
    internal bool Missing => Bitmap is null;
}
internal record Piece(string Title, Picture Image, Rect Frame)
{
    internal Guid Id { get; init; } = Guid.NewGuid();
    internal Rect Source { get; init; } = Whole;
    internal static Rect Whole => new(0, 0, 1, 1);
    internal Rect[] Rings { get; init; } = [];
    internal string Note { get; init; } = "";
    internal Decision Status { get; init; }
    internal static Rect Project(Rect unit, Rect bounds) =>
        new(bounds.X + unit.X * bounds.Width, bounds.Y + unit.Y * bounds.Height,
            unit.Width * bounds.Width, unit.Height * bounds.Height);
    internal static Rect Relative(Rect box, Rect bounds) =>
        new((box.X - bounds.X) / bounds.Width, (box.Y - bounds.Y) / bounds.Height,
            box.Width / bounds.Width, box.Height / bounds.Height);
    internal static Rect Uncrop(Rect frame, Rect source)
    {
        double w = frame.Width / source.Width, h = frame.Height / source.Height;
        return new(frame.X - source.X * w, frame.Y - source.Y * h, w, h);
    }
    internal Piece Detail(Rect region, Rect frame) =>
        new(Title + " · 局部", Image, frame) { Source = Project(region, Source) };
}

internal sealed class Camera
{
    public Point Center;
    public double Scale = 1;
    public Point ToScreen(Point point, Point pivot) => pivot + (point - Center) * Scale;
    public Point ToWorld(Point point, Point pivot) => Center + (point - pivot) / Scale;
    public void Zoom(double multiplier, Point anchor, Point pivot)
    {
        var world = ToWorld(anchor, pivot);
        Scale = Math.Clamp(Scale * multiplier, .015, 48);
        Center = world - (anchor - pivot) / Scale;
    }
    public void Fit(Rect bounds, Size size)
    {
        Center = new(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        Scale = Math.Clamp(Math.Min(size.Width / bounds.Width, size.Height / bounds.Height), .015, 48);
    }
}

internal sealed class Workspace
{
    // Snapshots share immutable image data. A completed gesture produces a single entry.
    private record State(List<Piece> Items, Guid[] Selection);
    private readonly List<State> undo = [], redo = [];
    internal List<Piece> Items { get; private set; } = [];
    internal List<Guid> Selected { get; } = [];
    internal Piece? Current => Selected.Count == 1 ? Find(Selected[0]) : null;
    internal Piece? Find(Guid id) => Items.Find(p => p.Id == id);
    internal bool CanUndo => undo.Count > 0;
    internal bool CanRedo => redo.Count > 0;
    internal void Select(params Guid[] ids) { Selected.Clear(); Selected.AddRange(ids); }
    internal void Reset(List<Piece> pieces, Guid[] selection)
    {
        undo.Clear();
        redo.Clear();
        Items = pieces;
        Select(selection);
    }
    internal void Relink(Picture missing, Picture candidate)
    {
        if (missing.File.Hash != candidate.File.Hash || candidate.Missing)
            throw new InvalidDataException("所选文件与原图内容不同，保留原来的批注和位置。");
        Commit(Items.Select(p => p.Image.File == missing.File ? p with { Image = candidate } : p));
    }
    internal void Commit(IEnumerable<Piece> next, Guid[]? selection = null)
    {
        var result = next.ToList();
        if (result.SequenceEqual(Items)) return;
        undo.Add(new(Items, Selected.ToArray()));
        if (undo.Count > 80) undo.RemoveAt(0);
        redo.Clear();
        Items = result;
        if (selection != null) Select(selection);
        Selected.RemoveAll(id => Find(id) == null);
    }
    internal void Replace(Piece edited) => Commit(Items.Select(p => p.Id == edited.Id ? edited : p));
    internal void Travel(bool forward)
    {
        var from = forward ? redo : undo;
        var to = forward ? undo : redo;
        if (from.Count == 0) return;
        to.Add(new(Items, Selected.ToArray()));
        var old = from[^1];
        from.RemoveAt(from.Count - 1);
        Items = old.Items;
        Select(old.Selection);
    }
    internal Rect FreeSpace(Rect near, double width, double height)
    {
        var candidate = new Rect(near.Right + 64, near.Top, width, height);
        foreach (var p in Items.OrderBy(p => p.Frame.X))
        {
            var padded = p.Frame;
            padded.Inflate(42, 82);
            if (candidate.IntersectsWith(padded)) candidate.X = p.Frame.Right + 64;
        }
        return candidate;
    }
}

internal static class Pictures
{
    internal static Picture Read(string path) => Read(path, null);
    internal static Picture Read(string path, string? expected, int limit=2560)
    {
        using var stream = File.OpenRead(path);
        string hash = Convert.ToHexString(SHA256.HashData(stream));
        if(expected != null && hash != expected)
            throw new InvalidDataException("文件内容发生变化，请选择原先的图片。");
        stream.Position = 0;
        Picture Wrap(BitmapSource bitmap) => new(new ImageRef(Path.GetFullPath(path),hash,
            bitmap.PixelWidth,bitmap.PixelHeight),bitmap);
        var meta = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        int orientation = 1;
        try
        {
            if (meta.Metadata is BitmapMetadata info &&
                info.GetQuery("/app1/ifd/{ushort=274}") is ushort o) orientation = o;
        }
        catch (NotSupportedException) { }
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        if (Math.Max(meta.PixelWidth, meta.PixelHeight) > limit)
        {
            if (meta.PixelWidth > meta.PixelHeight) image.DecodePixelWidth = limit;
            else image.DecodePixelHeight = limit;
        }
        image.EndInit();
        image.Freeze();
        if (orientation is <2 or >8) return Wrap(image);
        var m = Matrix.Identity;
        if (orientation is 2 or 4 or 5 or 7) m.Scale(-1, 1);
        m.Rotate(orientation switch { 3 or 4 => 180, 5 or 8 => 270, 6 or 7 => 90, _ => 0 });
        var corrected = new TransformedBitmap(image, new MatrixTransform(m));
        corrected.Freeze();
        return Wrap(corrected);
    }
}
