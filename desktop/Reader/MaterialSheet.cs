using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DesignAtlas;

// Metadata drives navigation. Only a full match to one of the assembly resources can open a live sample.
internal sealed class MaterialSheet
{
    internal static readonly IReadOnlyList<MaterialSheet> All = ReadEdition();
    internal string Id { get; }
    internal string Name { get; }
    public string Label { get; }
    internal string SearchText { get; }
    internal string Document { get; }

    private MaterialSheet(JsonElement item, int order)
    {
        Id = item.GetProperty("id").GetString()!;
        string group = item.GetProperty("group").GetString()!;
        string title = item.GetProperty("title").GetString()!;
        string english = item.GetProperty("titleEn").GetString()!;
        var entry = ReaderIndex.Resources.Single(r =>
            r.Snippet == Id && r.Examples?.FirstOrDefault() == ReaderIndex.Materials.Reference);
        Name = title == english ? title : $"{title} · {english}";
        Label = $"{order:00}    {group}    /    {title}";
        SearchText = $"{Id} {Name} {group} {entry.Name} {string.Join(' ', entry.Tags)} {entry.Use}";
        Document = ReaderIndex.Read("Material." + Id + ".html").ReplaceLineEndings("\n");
        if (!Document.Contains($"data-host=\"web\" data-key=\"{Id}\"", StringComparison.Ordinal))
            throw new InvalidDataException("内置图册与试样不符");
    }

    private static IReadOnlyList<MaterialSheet> ReadEdition()
    {
        using var edition = JsonDocument.Parse(ReaderIndex.Read("Materials.json"));
        var items = edition.RootElement.EnumerateArray().Select((item, i) => new MaterialSheet(item, i + 1)).ToArray();
        if (items.Length == 0 || items.Select(x => x.Id).Distinct().Count() != items.Length)
            throw new InvalidDataException("内置图册缺失或重复");
        return Array.AsReadOnly(items);
    }

    internal static MaterialSheet? Match(string extension, string source)
    {
        if (extension is not ("html" or "htm") || source.Length == 0) return null;
        string normalized = source.ReplaceLineEndings("\n");
        var exact = All.FirstOrDefault(item => item.Document == normalized);
        if (exact != null) return exact;
        // One earlier published specimen has a documented interruption bug. Match the full artifact
        // by its digest and display the corrected built-in version. Do not load old code into WebView.
        if (Encoding.UTF8.GetByteCount(normalized) != 95395) return null;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized))) ==
            "E7CFE92A7DF70A412B69E3FABE4D3C8731B0C52FD4850B1BD17ECE891C6AC6C2"
            ? All.Single(item => item.Id == "motion-animate") : null;
    }

    internal static MaterialSheet For(string query, MaterialSheet? current)
    {
        var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (terms.Length == 0) return current ?? All[0];
        int Score(MaterialSheet item) => terms.Sum(term =>
            term.Equals(item.Id, StringComparison.OrdinalIgnoreCase) ? 5 :
            item.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ? 3 :
            item.SearchText.Contains(term, StringComparison.OrdinalIgnoreCase) ? 1 : 0);
        var best = All.MaxBy(Score)!;
        return current != null && Score(current) == Score(best) ? current : best;
    }
}
