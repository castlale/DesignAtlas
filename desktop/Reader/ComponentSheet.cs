using System.IO;
using System.Text.Json;

namespace DesignAtlas;

// A sheet can only be constructed from a row of the bundled gallery.
// The imported HTML is compared as text, never parsed as a program or forwarded here.
internal sealed class ComponentSheet
{
    private const string Marker = "<script type=\"application/json\" id=\"samples\">";
    private static readonly string Header, Footer;
    private static readonly Dictionary<string, ComponentSheet> Rows = new(StringComparer.Ordinal);
    internal static IReadOnlyCollection<ComponentSheet> All => Rows.Values;
    internal string Key { get; }
    internal string Name { get; }
    internal string Code { get; }
    private readonly string data;
    internal string Document => Header + data + Footer;

    static ComponentSheet()
    {
        string page = ReaderIndex.Bootstrap.Document;
        int marker = page.IndexOf(Marker, StringComparison.Ordinal);
        if (marker < 0) throw new InvalidDataException("内置组件目录缺失");
        int start = marker + Marker.Length;
        int end = page.IndexOf("</script>", start, StringComparison.Ordinal);
        if (end <= start) throw new InvalidDataException("内置组件目录不完整");
        Header = page[..start];
        Footer = page[end..];
        using var doc = JsonDocument.Parse(page[start..end]);
        foreach (var entry in doc.RootElement.EnumerateArray())
        {
            var sheet = new ComponentSheet(entry);
            Rows.Add(sheet.data, sheet);
        }
    }

    private ComponentSheet(JsonElement entry)
    {
        data = "[" + entry.GetRawText() + "]";
        Key = entry.GetProperty("key").GetString()!;
        Name = entry.GetProperty("name").GetString()!;
        Code = entry.GetProperty("code").GetString()!;
    }

    internal static ComponentSheet? Match(string extension, string text)
    {
        if (extension is not ("html" or "htm") || text.Length <= Header.Length + Footer.Length) return null;
        string page = text.ReplaceLineEndings("\n");
        return page.Length > Header.Length + Footer.Length && page.StartsWith(Header, StringComparison.Ordinal)
            && page.EndsWith(Footer, StringComparison.Ordinal)
                ? Rows.GetValueOrDefault(page[Header.Length..^Footer.Length]) : null;
    }
}
