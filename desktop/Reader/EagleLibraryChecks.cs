#if DEBUG
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DesignAtlas;

internal static class EagleLibraryChecks
{
    private static string ItemPath(string root, string id) => Path.Combine(root, "images", id + ".info");

    internal static void Add(string root, string id, string name, string extension, string group, byte[] data)
    {
        string dir = Directory.CreateDirectory(ItemPath(root, id)).FullName;
        File.WriteAllBytes(Path.Combine(dir, name + "." + extension), data);
        File.WriteAllBytes(Path.Combine(dir, "metadata.json"), JsonSerializer.SerializeToUtf8Bytes(new
        {
            id, name, ext = extension, size = data.Length, folders = new[] { group }, isDeleted = false,
            tags = new[] { "示例" }, annotation = "用于只读核对", url = "https://api.eagle.cool/library/info"
        }));
    }

    internal static void CreateFixture(string folder)
    {
        if (Directory.CreateDirectory(folder).EnumerateFileSystemInfos().Any()) throw new IOException("夹具目录必须为空");
        var children = new[] {
            new { id = "Topic", name = "001 · 图像示例", password = "" },
            new { id = "Daily", name = "每日研究", password = "" },
            new { id = "Asset", name = "设计元件", password = "" },
            new { id = "Private", name = "项目复盘", password = "" },
            new { id = "Locked", name = "002 · 已锁定", password = "locked" }
        };
        var folders = new[] { new { id = "Atlas", name = "Design Atlas", children } };
        File.WriteAllBytes(Path.Combine(folder, "metadata.json"), JsonSerializer.SerializeToUtf8Bytes(new { folders }));
        Add(folder, "TXT1", "纸上的一道折痕", "txt", "Daily", "折起一角后，字与图还在同一条线上吗？"u8.ToArray());
        Add(folder, "CODE1", "折页", "js", "Asset", "const fold = width => width / 2;"u8.ToArray());
        Add(folder, "IMG1", "从暗到亮", "png", "Topic", Gradient(96, 48));
    }

    private static byte[] Gradient(int width, int height)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Gray8, null,
            Enumerable.Range(0, width * height).Select(i => (byte)(i % width * 2 + 40)).ToArray(), width)));
        using var bytes = new MemoryStream();
        encoder.Save(bytes);
        return bytes.ToArray();
    }

    private sealed class Api(Func<string?> current) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Method != HttpMethod.Get || request.RequestUri?.AbsoluteUri != "http://127.0.0.1:41595/api/library/info")
                throw new Exception("Unexpected Eagle request");
            string path = current() ?? throw new HttpRequestException(HttpRequestError.ConnectionError, "offline");
            var data = new { library = new { path } };
            return Task.FromResult(new HttpResponseMessage
                { Content = new StringContent(JsonSerializer.Serialize(new { status = "success", data })) });
        }
    }

    internal static async Task<int> Run(string scratch)
    {
        int checkedCount = 0;
        void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Eagle: " + message);
            checkedCount++;
        }
        string root = Path.GetFullPath(Path.Combine(scratch, "eagle-" + Guid.NewGuid().ToString("N")));
        CreateFixture(root);
        string Meta(string id) => Path.Combine(ItemPath(root, id), "metadata.json");
        void Change(string id, string key, JsonNode value)
        {
            var node = JsonNode.Parse(File.ReadAllBytes(Meta(id)))!;
            node[key] = value;
            File.WriteAllText(Meta(id), node.ToJsonString());
        }
        var library = await EagleLibrary.LoadFixtureAsync(root);
        Require(library.Items.Select(i => i.Id).SequenceEqual(["TXT1", "CODE1", "IMG1"]) &&
            library.Skipped == 0 && library.Status.Contains("本机"), "offline order");
        var image = library.Items.Single(i => i.Id == "IMG1");
        var text = library.Items.Single(i => i.Id == "TXT1");
        var code = library.Items.Single(i => i.Id == "CODE1");
        Require(image.IsImage && !image.IsText && image.Folder.StartsWith("001") && image.SearchText.Contains("只读"), "image metadata");
        Require(text.IsText && text.SearchText.Contains("示例") && (await library.PreviewAsync(text)).Text.Contains("折起"), "text");
        Require(code.IsText && (await library.PreviewAsync(code)).Text.StartsWith("const fold"), "source is plain text");
        Require((await library.PreviewAsync(image, 48)).Image is { IsFrozen: true, PixelWidth: 48 }, "frozen preview");
        Require((await library.PreviewAsync(image with { Name = "other" })).Image == null, "alien item rejected");
        string thumb = Path.Combine(ItemPath(root, image.Id), image.Name + "_thumbnail.png");
        File.WriteAllBytes(thumb, "not an image"u8.ToArray());
        var fallback = await library.PreviewAsync(image, 24, true);
        Require(fallback.Image?.PixelWidth == 24 && fallback.Status.Contains("原图") &&
            File.ReadAllText(thumb) == "not an image", "bad thumbnail not overwritten");
        var unrelated = Gradient(16, 16);
        File.WriteAllBytes(thumb, unrelated);
        var reduced = await library.PreviewAsync(image, 32, true);
        Require(reduced.Image is { PixelWidth: 32, PixelHeight: 16, IsFrozen: true } &&
            reduced.Status.Contains("缩略图") && File.ReadAllBytes(thumb).SequenceEqual(unrelated), "ignore unrelated valid thumbnail");
        string original = Path.Combine(ItemPath(root, image.Id), image.Name + ".png");
        var sourcePng = File.ReadAllBytes(original);
        File.WriteAllBytes(original, new byte[sourcePng.Length]);
        Require((await library.PreviewAsync(image, 32, true)).Image == null, "no thumbnail if original changed");
        File.WriteAllBytes(original, sourcePng);

        string? path = null;
        using var api = new HttpClient(new Api(() => path));
        var offline = await EagleLibrary.LoadFixtureAsync(root, api: api);
        Require(offline.Items.Count == 3 && (await offline.PreviewAsync(offline.Items[0])).Text.Contains("折起"), "offline API");
        using var timeout = new HttpClient(new Api(() => throw new TaskCanceledException("timeout")));
        var unknown = await EagleLibrary.LoadFixtureAsync(root, api: timeout);
        Require(unknown.Items.Count == 0 && unknown.Status.Contains("无法核对"), "timeout is not evidence of an offline library");
        path = "relative.library";
        Require((await EagleLibrary.LoadFixtureAsync(root, api: api)).Items.Count == 0, "invalid API path");
        path = root;
        var live = await EagleLibrary.LoadFixtureAsync(root, api: api);
        Require(live.Items.Count == 3 && live.Status.Contains("已连接"), "live path");
        path = Path.Combine(root, "other.library");
        Require((await EagleLibrary.LoadFixtureAsync(root, api: api)).Items.Count == 0, "wrong library");
        Require((await offline.PreviewAsync(offline.Items[0])).Text == "", "different library after offline load");
        Require((await live.PreviewAsync(live.Items.Single(i => i.Id == "TXT1"))).Text == "", "changed after load");
        int calls = 0;
        using var changing = new HttpClient(new Api(() => ++calls == 1 ? root : path));
        Require((await EagleLibrary.LoadFixtureAsync(root, api: changing)).Items.Count == 0 && calls == 2, "changed during scan");
        int reconnects = 0;
        using var reconnect = new HttpClient(new Api(() => ++reconnects == 1 ? null : path));
        Require((await EagleLibrary.LoadFixtureAsync(root, api: reconnect)).Items.Count == 0, "changed during offline scan");
        int probes = 0;
        using var switching = new HttpClient(new Api(() => ++probes <= 3 ? root : path));
        var beforeSwitch = await EagleLibrary.LoadFixtureAsync(root, api: switching);
        Require((await beforeSwitch.PreviewAsync(beforeSwitch.Items[0])).Text == "" && probes == 4, "changed during preview");

        string file = Path.Combine(ItemPath(root, text.Id), text.Name + ".txt");
        byte[] saved = File.ReadAllBytes(file);
        var stamp = File.GetLastWriteTimeUtc(file);
        EagleLibrary unopened;
        using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
            unopened = await EagleLibrary.LoadFixtureAsync(root);
        Require(unopened.Items.Count == 3, "index does not open original contents");
        File.WriteAllBytes(file, Enumerable.Repeat((byte)'x', saved.Length).ToArray());
        File.SetLastWriteTimeUtc(file, stamp.AddSeconds(5));
        Require((await unopened.PreviewAsync(unopened.Items[0])).Text == "", "same length replacement before first preview");
        File.SetLastWriteTimeUtc(file, stamp);
        Require((await library.PreviewAsync(text)).Text == "", "previously viewed content changed with preserved timestamp");
        File.WriteAllBytes(file, saved);
        File.SetLastWriteTimeUtc(file, stamp);
        Require((await library.PreviewAsync(text)).Text.Contains("折起"), "restored contents");
        Change(text.Id, "annotation", "已改动");
        Require((await library.PreviewAsync(text)).Text == "", "changed metadata");
        Change(text.Id, "folders", new JsonArray("Topic", "Daily"));
        var multiple = await EagleLibrary.LoadFixtureAsync(root);
        Require(multiple.Items.Count == 3 && multiple.Items.Single(i => i.Id == text.Id).Folder == "每日研究",
            "all approved folder assignments use stable shelf priority");
        int during = 0;
        using var refiling = new HttpClient(new Api(() =>
        {
            if (++during == 4) Change(text.Id, "folders", new JsonArray("Private"));
            return root;
        }));
        var beforeMove = await EagleLibrary.LoadFixtureAsync(root, api: refiling);
        Require((await beforeMove.PreviewAsync(beforeMove.Items[0])).Text == "", "moved during final library check");
        Require((await multiple.PreviewAsync(multiple.Items[0])).Text == "", "moved item");
        Change(code.Id, "isDeleted", true);
        Require((await library.PreviewAsync(code)).Text == "", "deleted item");
        Add(root, "BOTH", "交叉", "txt", "Daily", [65]);
        Change("BOTH", "folders", new JsonArray("Daily", "Private"));
        Add(root, "LOCK", "锁定", "txt", "Locked", [65]);
        Add(root, "BIG", "过大", "js", "Asset", [65]);
        Change("BIG", "size", 2_000_000);
        Add(root, "BAD", "不完整", "txt", "Asset", [65]);
        Change("BAD", "size", 2);
        Add(root, "PATH", "路径", "txt", "Asset", [65]);
        Change("PATH", "name", @"..\outside");
        Add(root, "CORRUPT", "损坏", "txt", "Asset", [65]);
        File.WriteAllText(Meta("CORRUPT"), "{");
        Directory.CreateDirectory(ItemPath(root, "UNKNOWN"));
        Add(root, "PRIVATE", "范围外", "txt", "Private", [65]);
        Change("PRIVATE", "tags", new JsonObject());
        Add(root, "HTML", "示例", "html", "Asset", "<b>example</b>"u8.ToArray());
        Change("HTML", "url", "file:///C:/ignored");
        var safe = await EagleLibrary.LoadFixtureAsync(root);
        Require(safe.Items.Count == 2 && safe.Skipped == 3 && safe.Items.Any(i => i.Id == "IMG1"), "count only known selected invalid items");
        var html = safe.Items.Single(i => i.Id == "HTML");
        Require(html.Url == "" && (await safe.PreviewAsync(html)).Text == "<b>example</b>", "HTML stays plain");
        const string source = "file:///C:/private/a.txt 作者 https://example.org/a";
        Add(root, "DOC", "说明", "txt", "Daily", Encoding.UTF8.GetBytes(source));
        Add(root, "CSS", "样式", "css", "Asset", Encoding.UTF8.GetBytes(source));
        Change("DOC", "annotation", @"来源 C:\private notes\b.txt，作者");
        var docs = await EagleLibrary.LoadFixtureAsync(root);
        string copies = Path.Combine(scratch, "copies");
        CreateFixture(copies);
        Add(copies, "ZFILE", "折页", "js", "Asset", "1"u8.ToArray());
        Add(copies, "AFILE", "折页", "js", "Asset", "2"u8.ToArray());
        var ordered = ReaderIndex.Entries(Shelf.Eagle, new LocalLibrary(copies),
            await EagleLibrary.LoadFixtureAsync(copies)).Where(row => row.Title == "折页").ToArray();
        Require(ordered.Select(row => row.Id).SequenceEqual(["eagle/AFILE", "eagle/CODE1", "eagle/ZFILE"]) &&
            ordered.Select(row => row.Caption[..5]).SequenceEqual(["1 / 3","2 / 3","3 / 3"]),
            "duplicate labels follow stable list order even at equal file sizes");
        var doc = docs.Items.Single(i => i.Id == "DOC");
        var shown = await docs.PreviewAsync(doc);
        Require(doc.SearchText.Contains("，作者") && !doc.SearchText.Contains("private") &&
            !shown.Text.Contains("private") && shown.Text.EndsWith("作者 https://example.org/a") &&
            shown.Status.Contains("隐藏"), "hide private paths, keep credits");
        Require((await docs.PreviewAsync(docs.Items.Single(i => i.Id == "CSS"))).Text == source, "preserve source for matching");
        Require(EagleLibrary.RedactLocalPaths("file:///C:/private notes/report.txt https://example.org/a") ==
            "［本机路径已隐藏］ https://example.org/a", "file URI with literal spaces");
        string rootMeta = Path.Combine(root, "metadata.json");
        var tree = JsonNode.Parse(File.ReadAllBytes(rootMeta))!;
        tree["folders"]!.AsArray().Add(JsonNode.Parse("""{"name":12,"children":[null,{"id":7}]}"""));
        File.WriteAllText(rootMeta, tree.ToJsonString());
        Require((await EagleLibrary.LoadFixtureAsync(root)).Items.Count == docs.Items.Count, "unrelated damaged branch");
        tree["folders"]!.AsArray().Add(JsonNode.Parse("""{"id":"Other","children":[{"id":"Daily"}]}"""));
        File.WriteAllText(rootMeta, tree.ToJsonString());
        Require((await docs.PreviewAsync(doc)).Text == "" && (await EagleLibrary.LoadFixtureAsync(root)).Items.Count == 0,
            "ambiguous folder ID");
        File.WriteAllText(rootMeta, """{"folders":[],"folders":[]}""");
        Require((await safe.PreviewAsync(html)).Text == "" && (await EagleLibrary.LoadFixtureAsync(root)).Items.Count == 0, "invalid root");
        try { await library.PreviewAsync(image, cancellationToken: new CancellationToken(true)); Require(false, "not canceled"); }
        catch (OperationCanceledException) { checkedCount++; }
        return checkedCount;
    }
}
#endif
