using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;

namespace DesignAtlas;

internal sealed record EagleItem(string Id, string Name, string Folder, string Extension,
    string[] Tags, string Annotation, string Url)
{
    public bool IsImage => Extension is "png" or "jpg" or "jpeg" or "webp" or "gif";
    public bool IsText => Extension is "txt" or "md" or "js" or "css" or "html" or "htm" or "json" or "svg" or "xaml";
    public string SearchText => $"{Name} {Folder} {Extension} {string.Join(' ', Tags)} {Annotation}";
    internal string FolderId { get; init; } = "";
    internal long Size { get; init; }
    internal byte[] MetadataHash { get; init; } = [];
    internal (DateTime Created, DateTime Written) FileTimes { get; init; }
}

internal sealed record EaglePreview(string Text, BitmapSource? Image, string Status);

// This is a view of the selected library on disk, never a second import or a sync receipt.
internal sealed class EagleLibrary
{
    private const int MiB = 1024 * 1024, MaxEntries = 20000;
    private static readonly string Local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Agent_Projects", "Eagle", "设计素材.library");
    // Some Eagle notes and research texts contain file:/// links to local project directories.
    private static readonly Regex LocalPath = new(
        @"(?<![a-z])(?:file:/|[a-z]:[\\/]|\\\\[^\s\\/]+[\\/])[^\r\n\t　<>""|，；。]*?(?=(?: (?:作者 )?)?https?://|[\r\n\t　<>""|，；。]|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    internal static string RedactLocalPaths(string text) => LocalPath.Replace(text, "［本机路径已隐藏］");
    private static readonly Uri LibraryInfo = new("http://127.0.0.1:41595/api/library/info");
    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseProxy = false, UseCookies = false, ConnectTimeout = TimeSpan.FromMilliseconds(700)
    }) { Timeout = TimeSpan.FromSeconds(2), MaxResponseContentBufferSize = 4 * MiB };
    private readonly string root;
    private readonly HttpClient? api;
    private readonly State initial;
    private readonly ConcurrentDictionary<string, byte[]> viewed = new(StringComparer.Ordinal);
    private readonly object probeLock = new();
    private Task<State>? nextProbe;
    private volatile bool expired;
    public IReadOnlyList<EagleItem> Items { get; }
    public string Status { get; }
    public int Skipped { get; }

    private EagleLibrary(string path, HttpClient? api, string status, IReadOnlyList<EagleItem> items, int skipped = 0,
        State initial = State.Offline)
    {
        root = path;
        this.api = api;
        this.initial = initial;
        Items = items;
        Status = status;
        Skipped = skipped;
    }

    internal static Task<EagleLibrary> LoadAsync(CancellationToken cancellationToken = default) =>
        Load(Local, Client, cancellationToken);

#if DEBUG
    internal static Task<EagleLibrary> LoadFixtureAsync(string folder, CancellationToken cancellationToken = default,
        HttpClient? api = null) => Load(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)), api, cancellationToken);
#endif

    private enum State { Offline, Connected, WrongLibrary, Uncertain }

    private static bool MayBeListening()
    {
        // Windows can spend longer retrying a closed loopback port than the HTTP timeout.
        // Only a confirmed absence is offline. A listener still requires the official path check.
        try
        {
            return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(endpoint =>
                endpoint.Port == LibraryInfo.Port && (endpoint.Address.Equals(IPAddress.Loopback) ||
                endpoint.Address.Equals(IPAddress.Any) || endpoint.Address.Equals(IPAddress.IPv6Any)));
        }
        catch (NetworkInformationException) { return true; }
    }

    private static async Task<State> Probe(string path, HttpClient? api, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (api == null) return State.Offline;
        try
        {
            if (api == Client && !await Task.Run(MayBeListening, token).ConfigureAwait(false)) return State.Offline;
            using var response = await api.GetAsync(LibraryInfo, token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return State.Uncertain;
            var info = Json(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
            if (StringOf(info, "status") != "success") return State.Uncertain;
            string library = StringOf(info.GetProperty("data").GetProperty("library"), "path");
            if (!Path.IsPathFullyQualified(library)) return State.Uncertain;
            return string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(library)), path,
                StringComparison.OrdinalIgnoreCase) ? State.Connected : State.WrongLibrary;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return State.Uncertain; }
        catch (HttpRequestException ex)
        {
            return ex.HttpRequestError == HttpRequestError.ConnectionError &&
                ex.InnerException is null or SocketException { SocketErrorCode: SocketError.ConnectionRefused }
                ? State.Offline : State.Uncertain;
        }
        catch (Exception ex) when (Unreadable(ex)) { return State.Uncertain; }
    }

    private async Task<State> ProbeBatch()
    {
        // Only group callers that arrived before the request started. A completed image
        // always gets a new check, never a cached answer from before it was decoded.
        await Task.Delay(2).ConfigureAwait(false);
        lock (probeLock) nextProbe = null;
        var state = await Probe(root, api, CancellationToken.None).ConfigureAwait(false);
        if (state != initial) expired = true;
        return state;
    }

    private async Task<bool> StillCurrent(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (api == null) return true;
        Task<State> check;
        lock (probeLock)
        {
            if (expired) return false;
            check = nextProbe ??= ProbeBatch();
        }
        return await check.WaitAsync(token).ConfigureAwait(false) == initial && !expired;
    }

    private static async Task<EagleLibrary> Load(string path, HttpClient? api, CancellationToken token)
    {
        var state = await Probe(path, api, token).ConfigureAwait(false);
        if (state is State.WrongLibrary or State.Uncertain)
            return new(path, api, state == State.WrongLibrary ? "当前库非「设计素材」，未读取" : "无法核对当前库", []);
        try
        {
            var result = await Task.Run(() =>
            {
                var folders = Folders(path);
                var items = new List<EagleItem>();
                int skipped = 0, visited = 0;
                string status = state == State.Connected ? "已连接 · 设计素材" : "Eagle 未连接 · 本机设计素材";
                foreach (var dir in Directory.EnumerateDirectories(Path.Combine(path, "images"), "*.info"))
                {
                    token.ThrowIfCancellationRequested();
                    if (++visited > MaxEntries) { status += " · 已达扫描上限"; break; }
                    if (Selected(dir, folders) is not { } selected) continue;
                    try { items.Add(ReadItem(dir, selected)); }
                    catch (Exception ex) when (Unreadable(ex)) { skipped++; }
                }
                if (skipped != 0) status += $" · 跳过 {skipped} 条";
                return new EagleLibrary(path, api, status, items.OrderByDescending(x => x.Folder == "每日研究")
                    .ThenByDescending(x => x.Folder, StringComparer.Ordinal)
                    .ThenByDescending(x => x.Folder == "每日研究" ? x.Name : "", StringComparer.Ordinal)
                    .ThenBy(x => x.Name, StringComparer.Ordinal).ThenBy(x => x.Id, StringComparer.Ordinal)
                    .ToList().AsReadOnly(), skipped, state);
            }, token).ConfigureAwait(false);
            if (await Probe(path, api, token).ConfigureAwait(false) != state)
                return new(path, api, "Eagle 连接或资料库已变化，请刷新", []);
            return result;
        }
        catch (Exception ex) when (Unreadable(ex))
        {
            return new(path, api, "无法读取本机「设计素材」中的 Design Atlas 目录", []);
        }
    }

    private static Dictionary<string, string> Folders(string path)
    {
        for (var parent = new DirectoryInfo(path); parent != null; parent = parent.Parent) Plain(parent.FullName);
        Plain(Path.Combine(path, "images"));
        var roots = Json(Bytes(Path.Combine(path, "metadata.json"), 4 * MiB)).GetProperty("folders");
        var atlas = roots.EnumerateArray().Single(x => StringOf(x, "name") == "Design Atlas");
        static bool Public(JsonElement f) => f.ValueKind == JsonValueKind.Object &&
            (!f.TryGetProperty("password", out var p) || p.ValueKind == JsonValueKind.String && p.ValueEquals("")) &&
            (!f.TryGetProperty("isDeleted", out var deleted) || deleted.ValueKind == JsonValueKind.False);
        if (!Public(atlas)) throw new InvalidDataException();
        var allowed = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var folder in atlas.GetProperty("children").EnumerateArray())
        {
            if (!Public(folder)) continue;
            string id = StringOf(folder, "id"), name = StringOf(folder, "name");
            if (!ValidId(id) || LocalPath.IsMatch(name)) continue;
            if (name is "每日研究" or "资源" or "设计资源" or "设计元件" ||
                Regex.IsMatch(name, @"\A(?!000)[0-9]{3} · \S[^\r\n]{0,180}\z"))
                allowed.Add(id, name);
        }
        // Item metadata records only IDs. An ID shared with a private branch is ambiguous.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void CheckIds(JsonElement nodes)
        {
            foreach (var folder in nodes.EnumerateArray())
            {
                if (folder.ValueKind != JsonValueKind.Object) continue;
                string id = StringOf(folder, "id");
                if (allowed.ContainsKey(id) && !seen.Add(id)) throw new InvalidDataException();
                if (folder.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
                    CheckIds(children);
            }
        }
        CheckIds(roots);
        return allowed;
    }

    private sealed record Entry(JsonElement Metadata, string FolderId, string Folder, byte[] MetadataHash);

    private static Entry? Selected(string dir, Dictionary<string, string> allowed)
    {
        // We use item metadata for membership. Unknown ownership must not contribute
        // to the selected folders' error count or expose unrelated fields.
        try
        {
            Plain(dir);
            var bytes = Bytes(Path.Combine(dir, "metadata.json"), MiB);
            var meta = Json(bytes);
            if (meta.GetProperty("isDeleted").ValueKind != JsonValueKind.False) return null;
            string[] ids = meta.GetProperty("folders").EnumerateArray().Select(f => f.GetString() ?? "").ToArray();
            if (ids.Length == 0 || ids.Any(id => !allowed.ContainsKey(id))) return null;
            // Use one stable shelf in the same order as the reader, regardless of Eagle's array order.
            string id = ids.OrderByDescending(i => allowed[i] == "每日研究")
                .ThenByDescending(i => allowed[i], StringComparer.Ordinal).ThenBy(i => i, StringComparer.Ordinal).First();
            return new(meta, id, allowed[id], SHA256.HashData(bytes));
        }
        catch (Exception ex) when (Unreadable(ex)) { return null; }
    }

    private static EagleItem ReadItem(string dir, Entry selected)
    {
        var meta = selected.Metadata;
        string id = StringOf(meta, "id"), name = StringOf(meta, "name"), ext = StringOf(meta, "ext").ToLowerInvariant();
        if (!ValidId(id) || Path.GetFileName(dir) != id + ".info" || name.Length is 0 or > 245 ||
            name.Trim(' ', '.') != name || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            (ext == "json" && name.Equals("metadata", StringComparison.OrdinalIgnoreCase))) throw new InvalidDataException();
        string url = StringOf(meta, "url");
        if (url.Length > 2048 || !Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != "https" ||
            u.UserInfo.Length != 0 || u.IsLoopback || url.Any(char.IsControl) || LocalPath.IsMatch(Uri.UnescapeDataString(url))) url = "";
        string[] tags = meta.TryGetProperty("tags", out var tagList)
            ? tagList.EnumerateArray().Take(64).Select(t => t.GetString() ?? "")
                .Where(t => t.Length is > 0 and <= 128).Select(RedactLocalPaths).ToArray()
            : [];
        string annotation = StringOf(meta, "annotation");
        var item = new EagleItem(id, name, selected.Folder, ext, tags, RedactLocalPaths(annotation[..Math.Min(4096, annotation.Length)]), url)
            { FolderId = selected.FolderId, Size = meta.GetProperty("size").GetInt64(), MetadataHash = selected.MetadataHash };
        if ((!item.IsImage && !item.IsText) || item.Size <= 0 || item.Size > (item.IsImage ? 24 * MiB : MiB))
            throw new InvalidDataException();
        return item with { FileTimes = Times(Path.Combine(dir, name + "." + ext), item.Size) };
    }

    private static (DateTime Created, DateTime Written) Times(string file, long size)
    {
        var info = new FileInfo(file);
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length != size) throw new InvalidDataException();
        return (info.CreationTimeUtc, info.LastWriteTimeUtc);
    }

    private bool Unchanged(string dir, string file, EagleItem item)
    {
        var current = Selected(dir, Folders(root));
        return current != null && current.FolderId == item.FolderId && current.Folder == item.Folder &&
            current.MetadataHash.AsSpan().SequenceEqual(item.MetadataHash) && Times(file, item.Size) == item.FileTimes;
    }

    internal async Task<EaglePreview> PreviewAsync(EagleItem item, int width = 1400, bool thumbnail = false,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Items.Any(x => ReferenceEquals(x, item))) return new("", null, "条目已过期，请刷新");
        try
        {
            // A live session must not silently turn into an offline snapshot after switching libraries.
            if (!await StillCurrent(cancellationToken).ConfigureAwait(false))
                return new("", null, "Eagle 连接或资料库已变化，请刷新");
            string dir = Path.Combine(root, "images", item.Id + ".info");
            string file = Path.Combine(dir, item.Name + "." + item.Extension);
            var preview = await Task.Run(() =>
            {
                if (!Unchanged(dir, file, item))
                    return new EaglePreview("", null, "条目已改变，请刷新");
                cancellationToken.ThrowIfCancellationRequested();
                // Indexing checks file attributes only. Keep a digest from the first actual read.
                // The original is the only source for thumbnails, since sidecars lack a revision.
                byte[] data = Bytes(file, (int)item.Size);
                cancellationToken.ThrowIfCancellationRequested();
                var digest = SHA256.HashData(data);
                if (data.Length != item.Size || !viewed.GetOrAdd(item.Id, digest).AsSpan().SequenceEqual(digest))
                    return new EaglePreview("", null, "条目已改变，请刷新");
                if (item.IsImage) return Image(data, width, thumbnail, item.Extension);
                string text = new UTF8Encoding(false, true).GetString(data).TrimStart('\uFEFF');
                if (text.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t'))) throw new InvalidDataException();
                string visible = item.Extension is "txt" or "md" ? RedactLocalPaths(text) : text;
                return new EaglePreview(visible, null, visible == text ? "纯文本" : "纯文本 · 本机路径已隐藏");
            }, cancellationToken).ConfigureAwait(false);
            if (!await StillCurrent(cancellationToken).ConfigureAwait(false))
                return new("", null, "Eagle 连接或资料库已变化，请刷新");
            if (!Unchanged(dir, file, item) || expired)
                return new("", null, "条目已改变，请刷新");
            cancellationToken.ThrowIfCancellationRequested();
            return preview;
        }
        catch (Exception ex) when (Unreadable(ex)) { return new("", null, "文件缺失、已改变或无法预览"); }
    }

    private static EaglePreview Image(byte[] data, int width, bool thumbnail, string original)
    {
        ReadOnlySpan<byte> bytes = data;
        string format = bytes is [137, 80, 78, 71, 13, 10, 26, 10, .., 73, 69, 78, 68, 174, 66, 96, 130] ? "PNG" :
            bytes is [255, 216, 255, .., 255, 217] ? "JPEG" :
            bytes.Length > 12 && bytes.StartsWith("RIFF"u8) && bytes[8..].StartsWith("WEBP"u8) &&
            BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]) == bytes.Length - 8 ? "WebP" :
            (bytes.StartsWith("GIF87a"u8) || bytes.StartsWith("GIF89a"u8)) && bytes[^1] == 59 ? "GIF" : throw new InvalidDataException();
        if (!format.Equals(original == "jpg" ? "jpeg" : original, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        using var stream = new MemoryStream(data, false);
        var frame = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
        if (frame.PixelWidth is < 1 or > 12288 || frame.PixelHeight is < 1 or > 12288 ||
            (long)frame.PixelWidth * frame.PixelHeight > 24_000_000) throw new InvalidDataException();
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        int max = thumbnail ? 512 : 4096;
        int target = Math.Min(frame.PixelWidth, Math.Clamp(width, 1, max));
        if ((long)target * frame.PixelHeight > (long)max * frame.PixelWidth) image.DecodePixelHeight = max;
        else image.DecodePixelWidth = target;
        image.EndInit();
        if (image.PixelWidth < 1 || image.PixelWidth > target || image.PixelHeight < 1 || image.PixelHeight > max)
            throw new InvalidDataException();
        image.Freeze();
        return new("", image, format + (thumbnail ? " · 原图缩略图" : " · 原图"));
    }

    private static void Plain(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException();
    }

    private static byte[] Bytes(string path, int limit)
    {
        Plain(path);
        using var stream = File.OpenRead(path);
        if (stream.Length <= 0 || stream.Length > limit) throw new InvalidDataException();
        byte[] bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static JsonElement Json(ReadOnlySpan<byte> bytes) => JsonElement.Parse(
        bytes.StartsWith(Encoding.UTF8.Preamble) ? bytes[Encoding.UTF8.Preamble.Length..] : bytes,
        new JsonDocumentOptions { AllowDuplicateProperties = false });
    private static string StringOf(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var field) &&
        field.ValueKind == JsonValueKind.String ? field.GetString()! : "";
    private static bool ValidId(string id) => id.Length is > 0 and <= 80 && id.All(char.IsAsciiLetterOrDigit);
    private static bool Unreadable(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException
        or JsonException or KeyNotFoundException or ArgumentException or InvalidOperationException or NotSupportedException
        or FormatException or COMException or OverflowException;
}
