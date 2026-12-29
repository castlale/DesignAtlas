using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesignAtlas;

internal static class LocalMedia
{
    internal static Brush Solid(string color)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        b.Freeze();
        return b;
    }

    internal static bool Recoverable(Exception ex) => ex is IOException or
        UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException or
        NotSupportedException or ArgumentException or FormatException or System.Runtime.InteropServices.COMException;
}

internal record ImageRef(string Path,string Hash,int Width,int Height);
internal record Picture(ImageRef File, BitmapSource? Bitmap)
{
    internal int PixelWidth => File.Width;
    internal int PixelHeight => File.Height;
    internal bool Missing => Bitmap is null;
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
