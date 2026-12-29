using System.IO;
using System.Text;
using System.Text.Json;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DesignAtlas;

internal enum Shelf { Topics, Daily, Studies, Eagle }

internal sealed record ResourceChoice(string Id, string Name, string Kind, string[] Tags, string Platform,
    string Use, string Avoid, string Url, string Terms, string Checked, string? Snippet = null, string[]? Examples = null);

internal sealed record DesignPattern(string Id, string Name, string[] Tags, string Use, string Avoid,
    string Url, string Principle, string Check, string[] Links, string[]? Examples = null);

internal sealed record StudyReport(string Id, string Date, string Title, string Body);
internal sealed record StudyExample(string Id, string Name, string Document, string Reference, string File = "index.html");

internal sealed record ReadingEntry(string Id, string Title, string Caption, string Text, object Content)
{
    public string Label => Title;
    public string Line => Caption;
    public object? Thumbnail => Content switch
    {
        EagleItem { IsImage: true } item => item,
        Topic topic => topic.Works.FirstOrDefault(),
        _ => null
    };

    internal bool Matches(string[] terms) => terms.All(term =>
        Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        Caption.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        Id.Contains(term, StringComparison.OrdinalIgnoreCase) ||
        Text.Contains(term, StringComparison.OrdinalIgnoreCase));
}

internal static class ReaderIndex
{
    internal static string Read(string key)
    {
        using var stream = typeof(ReaderIndex).Assembly.GetManifestResourceStream("DesignAtlas.Reader." + key)
            ?? throw new InvalidDataException("缺少内置资料 " + key);
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true));
        return reader.ReadToEnd();
    }

    internal static readonly ResourceChoice[] Resources =
        JsonSerializer.Deserialize<ResourceChoice[]>(Read("Resources.json"), JsonSerializerOptions.Web) ?? [];
    internal static readonly DesignPattern[] Patterns =
        JsonSerializer.Deserialize<DesignPattern[]>(Read("Patterns.json"), JsonSerializerOptions.Web) ?? [];
    internal static readonly StudyExample Crossing =
        new("crossing", "青屿轮渡 · 班次查询", Read("Crossing.html"), "examples/crossing/README.md");
    internal static readonly StudyExample Notice =
        new("print", "青屿轮渡 · 停航公告", Read("Notice.html"), "examples/crossing/print/README.md");
    internal static readonly StudyExample Bootstrap =
        new("bootstrap", "Bootstrap · 36 个组件", Read("Bootstrap.html").ReplaceLineEndings("\n"), "examples/bootstrap/README.md");
    internal static readonly StudyExample Fare =
        new("fare", "青屿轮渡 · 单程票价试算", Read("Fare.html").ReplaceLineEndings("\n"), "examples/bootstrap/README.md", "booking.html");
    internal static readonly StudyExample Exhibition =
        new("florilegium", "花期之外 · 三种版式", Read("Exhibition.html").ReplaceLineEndings("\n"), "examples/florilegium/README.md");
    // The native picker selects a single packaged material. It has no file access or iframe navigation.
    internal static readonly StudyExample Materials =
        new("materials", "设计材料 · 13 个样本", "", "examples/materials/README.md");
    internal static readonly StudyExample[] Examples = [Exhibition, Materials, Bootstrap, Fare, Crossing, Notice];

    // Only a whole document can identify a packaged example. Even on a match, the
    // executable document comes from the program, never the supplied bytes.
    internal static StudyExample? Counterpart(string extension, string source)
    {
        if (extension is not ("html" or "htm") || source.Length == 0) return null;
        string text = source.ReplaceLineEndings("\n");
        return Examples.SingleOrDefault(e => e.Document.ReplaceLineEndings("\n") == text);
    }

    // An unpacked build uses only its adjacent library. In a local checkout the
    // published preview may also be under .local/<preview> or .local/<stage>/<preview>.
    internal static string ResearchRoot(string directory)
    {
        var install = new DirectoryInfo(directory);
        int remaining = 6;
        for (var d = install; d != null && remaining-- > 0; d = d.Parent)
        {
            if (d.Name == ".local" && d.Parent != null &&
                File.Exists(Path.Combine(d.Parent.FullName, "desktop", "DesignAtlas.csproj")) &&
                File.Exists(Path.Combine(d.Parent.FullName, "DESIGN.md"))) return d.FullName;
            if (d.Name == "Reader" && d.Parent?.Name == "desktop" &&
                File.Exists(Path.Combine(d.FullName, "DesignAtlas.Reader.csproj")))
                return Path.Combine(d.Parent.Parent!.FullName, ".local");
        }
        return Path.Combine(install.FullName, "library");
    }

    internal static (LocalLibrary Library, List<StudyReport> Reports, int Skipped) LoadResearch(string root)
    {
        var result = new LocalLibrary(root) { FinalReadingsOnly = true };
        if (Directory.Exists(root) && File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("资料目录需要直接位于本机。");
        result.LoadResearch();
        // Only explicitly selected final readings. Never discover lab notebooks, drafts or projects.
        var reports = new List<StudyReport>();
        var folder = new DirectoryInfo(Path.Combine(root, "reader-studies"));
        int skipped = 0;
        try
        {
            if (folder.Exists && !folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
            foreach (var file in folder.EnumerateFiles("*.md").OrderByDescending(f => f.Name, StringComparer.Ordinal))
            {
                if (!Regex.IsMatch(file.Name, @"\A\d{4}-\d{2}-\d{2}-[a-z0-9][a-z0-9-]{0,63}\.md\z") ||
                    !DateOnly.TryParseExact(file.Name[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out _)) continue;
                try
                {
                    if (file.Length > 128_000 || file.Attributes.HasFlag(FileAttributes.ReparsePoint))
                        throw new InvalidDataException();
                    var parts = File.ReadAllText(file.FullName, new UTF8Encoding(false, true))
                        .ReplaceLineEndings("\n").Split('\n', 2);
                    if (parts.Length != 2 || !parts[0].StartsWith("# ") || parts[0].Trim().Length is < 3 or > 120 ||
                        string.IsNullOrWhiteSpace(parts[1])) throw new InvalidDataException();
                    reports.Add(new StudyReport(Path.GetFileNameWithoutExtension(file.Name),
                        file.Name[..10], parts[0][2..].Trim(), parts[1].Trim()));
                }
                catch (Exception e) when (LocalMedia.Recoverable(e)) { skipped++; }
            }
        }
        catch (Exception e) when (LocalMedia.Recoverable(e)) { skipped++; }
        return (result, reports, skipped);
    }

    private static IEnumerable<Topic> AllTopics(LocalLibrary library)
    {
        foreach (var topic in library.Topics.Values.Reverse()) yield return topic;
        foreach (var (category, code, title) in new[] { (1, "002", "孟菲斯"), (0, "001", "瑞士国际主义") })
        {
            var works = library.Works.Where(x => x.Category == category).ToList();
            if (works.Count > 0) yield return new Topic(code, title, "", "", "", "", works);
        }
    }

    private static string Searchable(Study w) => $"{w.Author} {w.Year} {w.Name} {w.Title} {w.Note} {w.Tip}";

    private static IEnumerable<ReadingEntry> EagleEntries(EagleLibrary? eagle)
    {
        var items = eagle?.Items ?? [];
        var duplicates = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in items.GroupBy(i => (i.Name, i.Folder, i.Extension)))
        {
            int count = group.Count(), position = 0;
            if (count < 2) continue;
            foreach (var row in group) duplicates[row.Id] = $"{++position} / {count}";
        }
        foreach (var item in items.OrderByDescending(i => i.IsImage))
        {
            string caption = item.Folder + "    /    " + item.Extension.ToUpperInvariant();
            if (duplicates.TryGetValue(item.Id, out var number))
                caption = $"{number}    {item.Size:N0} B    ·    {item.Folder}";
            // Tags describe the type of file only. ShowEagle separately verifies every byte before preview.
            else if (item.Extension == "html")
            {
                if (item.Tags.Contains("Bootstrap 5.3.9")) caption = "组件示例    /    HTML";
                else if (item.Tags.Contains("Atlas Materials 01"))
                    caption = (item.Tags.Contains("动效") ? "动效示例" : "材料示例") + "    /    HTML";
            }
            yield return new ReadingEntry("eagle/" + item.Id, item.Name, caption, item.SearchText, item);
        }
    }

    internal static int PlateFor(Topic topic, string[] terms, int current)
    {
        current = Math.Max(current, 0);
        if (terms.Length == 0) return current;
        int Rank(Study work)
        {
            var text = Searchable(work);
            return terms.Sum(term => work.Name.Equals(term, StringComparison.OrdinalIgnoreCase) ? 4 :
                work.Title.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                work.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ? 2 :
                text.Contains(term, StringComparison.OrdinalIgnoreCase) ? 1 : 0);
        }
        int best = Rank(topic.Works[current]);
        for (int i = 0; i < topic.Works.Count; i++)
        {
            int rank = Rank(topic.Works[i]);
            if (rank > best) { current = i; best = rank; }
        }
        return current;
    }

    internal static IEnumerable<ReadingEntry> Entries(Shelf shelf, LocalLibrary library, EagleLibrary? eagle,
        IEnumerable<StudyReport>? reports = null) =>
        shelf switch
        {
            Shelf.Topics => AllTopics(library).Select(t => new ReadingEntry("topic/" + t.Code, t.Title,
                $"{t.Code}    /    {t.Works.Count} 件作品", t.Summary + "\n" + t.Article + "\n" +
                string.Join('\n', t.Works.Select(Searchable)), t)),
            Shelf.Daily => library.Issues.Where(i => i.Verified).Select(i => new ReadingEntry("daily/" + i.Date,
                i.Title.Length > 0 ? i.Title : i.State, i.Date, i.Body, i)),
            Shelf.Studies => [
                .. (reports ?? []).Select(r => new ReadingEntry("study/" + r.Id, r.Title,
                    r.Date + "    /    研读", r.Body, r)),
                new ReadingEntry("study/florilegium", Exhibition.Name, "交互案例    /    展览预约",
                    "图录 招贴 海报 场次表 对照 预约 日期 重选 花朵 博物馆 百合 余位 导览", Exhibition),
                new ReadingEntry("study/materials", Materials.Name, "材料图册    /    离线试用",
                    "字体 图标 纹理 动效 配色 图版 " + string.Join(' ', MaterialSheet.All.Select(m => m.SearchText)), Materials),
                new ReadingEntry("study/bootstrap", Bootstrap.Name, "组件图册    /    网页",
                    "组件库 控件 代码 表单 " + string.Join(' ', Resources.Where(r => r.Id.StartsWith("bootstrap-"))
                        .Select(r => r.Name + " " + string.Join(' ', r.Tags))), Bootstrap),
                new ReadingEntry("study/fare", Fare.Name, "交互案例    /    票价",
                    "组件组合 轮渡 船票 费用 票种 服务 客舱 表单 试算", Fare),
                new ReadingEntry("study/crossing", Crossing.Name, "交互案例    /    网页",
                "乘客 船期 时刻表 站务 泊位 余位 版式 信息层级 状态 停航 下一班 排版", Crossing),
                new ReadingEntry("study/print", Notice.Name, "纸面案例    /    A3",
                    "公告 告示 船期 乘客 泊位 停航 印刷 公共信息 版式 层级", Notice),
                .. Patterns.Select(p => new ReadingEntry("pattern/" + p.Id, p.Name,
                    "组合方法    /    " + p.Tags[0], string.Join(' ', p.Tags) + " " + p.Use +
                    " " + p.Principle + " " + p.Avoid + " " + p.Check + " " +
                    string.Join(' ', Resources.Where(r => p.Links.Contains("resource/" + r.Id)).Select(r => r.Name)), p))],
            Shelf.Eagle => EagleEntries(eagle),
            _ => []
        };
}
