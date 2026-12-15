using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DesignAtlas;

internal record DailyIssue(string Date,string State,string Title="",string Body="",string Hash="",
    string Item="",string Folder="",string VerifiedAt="",string Blob="")
{
    internal bool Verified=>Body.Length>0;
    internal bool HasReceipt=>Item.Length>0 && Folder.Length>0 && Verified;
    internal static DateTime Beijing=>DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8)).DateTime;
    internal static int MissingBetween(string newer,string older) =>
        Math.Max(0,(DateTime.ParseExact(newer,"yyyy-MM-dd",CultureInfo.InvariantCulture)-
                    DateTime.ParseExact(older,"yyyy-MM-dd",CultureInfo.InvariantCulture)).Days-1);

    internal static List<DailyIssue> Load(string root)
    {
        var result=new Dictionary<string,DailyIssue>();
        foreach(string kind in new[]{"synced","pending"})
        {
            var directory=Path.Combine(root,"daily-"+kind);
            if(!Directory.Exists(directory)) continue;
            foreach(string file in Directory.EnumerateFiles(directory,"????-??-??.json"))
            {
                string date=Path.GetFileNameWithoutExtension(file);
                if(!DateOnly.TryParseExact(date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out _)) continue;
                DailyIssue entry;
                try { entry=Read(file,date,kind); }
                catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or
                    InvalidOperationException or ArgumentException or NotSupportedException)
                {entry=new(date,"记录无法读取");}
                if(result.TryGetValue(date,out var old) && old.Verified)
                {
                    if(old.Blob.Length==0 || old.Blob!=entry.Blob)
                        result[date]=old with {State="有修订待核验 · 以下为已核验版"};
                }
                else result[date]=entry;
            }
        }
        return result.Values.OrderByDescending(i=>i.Date,StringComparer.Ordinal).ToList();
    }

    private static DailyIssue Read(string file,string date,string kind)
    {
        using var json=JsonDocument.Parse(File.ReadAllBytes(file));
        string Get(string key)=>json.RootElement.TryGetProperty(key,out var value)?value.GetString()??"":"";
        string name=Get("txt"), blob=Get("blob");
        if(Get("source")!=$"docs/daily/{date}.md" || Get("status")!=kind ||
            Path.GetFileName(name)!=name || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
            !name.EndsWith(".txt",StringComparison.OrdinalIgnoreCase)) return new(date,"记录与日期不符");
        var path=Path.Combine(Path.GetDirectoryName(file)!,name);
        if(!File.Exists(path)) return new(date,"正文缺失");
        if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint)) return new(date,"正文路径异常");
        var bytes=File.ReadAllBytes(path);
        string hash=Convert.ToHexString(SHA256.HashData(bytes));
        if(!hash.Equals(Get("sha256"),StringComparison.OrdinalIgnoreCase)) return new(date,"正文摘要不符");
        if(kind=="pending") return new(date,"等待本机核验与同步",Blob:blob);
        if(!hash.Equals(Get("verified_sha256"),StringComparison.OrdinalIgnoreCase)) return new(date,"回读摘要不符");
        var parts=new UTF8Encoding(false,true).GetString(bytes).TrimStart('\uFEFF').Split('\n',2);
        if(parts.Length!=2 || !parts[0].StartsWith(date,StringComparison.Ordinal) || string.IsNullOrWhiteSpace(parts[1]))
            return new(date,"正文格式或日期异常");
        string title=parts[0][date.Length..].Trim(' ','\r','|','｜','·','—');
        return new(date,"正文已核验",title,parts[1].Trim(),hash,Get("eagle_item_id"),
            Get("eagle_folder_id"),Get("verified_at"),blob);
    }
}

internal static class EagleReader
{
    private static readonly HttpClient Client=new(new HttpClientHandler {AllowAutoRedirect=false,UseProxy=false})
        {Timeout=TimeSpan.FromSeconds(3)};
    private static readonly string Library=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Agent_Projects","Eagle","设计素材.library");

    internal static async Task<string> Check(DailyIssue? issue,HttpClient? client=null)
    {
        try
        {
            var data=await (client??Client).GetByteArrayAsync("http://127.0.0.1:41595/api/library/info").ConfigureAwait(false);
            using var info=JsonDocument.Parse(data);
            if(info.RootElement.GetProperty("status").GetString()!="success") return "资料库信息不可用";
            var path=info.RootElement.GetProperty("data").GetProperty("library").GetProperty("path").GetString();
            if(!string.Equals(path,Library,StringComparison.OrdinalIgnoreCase)) return "当前库非「设计素材」";
            if(issue?.HasReceipt!=true) return "设计素材已连接 · 本期未核实";
            return await Task.Run(()=>VerifyItem(Library,issue)).ConfigureAwait(false);
        }
        catch(Exception ex) when(ex is HttpRequestException or TaskCanceledException) { return "未连接 · 暂无法回读"; }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or
            InvalidOperationException or KeyNotFoundException or ArgumentException or NotSupportedException)
        {return "无法核对条目";}
    }

    internal static string VerifyItem(string library,DailyIssue issue)
    {
        if(!issue.HasReceipt || !issue.Item.All(char.IsAsciiLetterOrDigit)) return "条目编号无效";
        var dir=Path.Combine(library,"images",issue.Item+".info");
        if(!File.Exists(Path.Combine(dir,"metadata.json"))) return "找不到原条目";
        using var json=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(dir,"metadata.json")));
        var meta=json.RootElement;
        if(meta.GetProperty("id").GetString()!=issue.Item || meta.GetProperty("ext").GetString()!="txt" ||
            meta.GetProperty("isDeleted").GetBoolean()) return "条目已删除或不匹配";
        if(!meta.GetProperty("folders").EnumerateArray().Any(x=>x.GetString()==issue.Folder))
            return "条目已移出原目录";
        var files=Directory.GetFiles(dir,"*.txt");
        if(files.Length!=1 || File.GetAttributes(files[0]).HasFlag(FileAttributes.ReparsePoint)) return "条目文件异常";
        using var stream=File.OpenRead(files[0]);
        return Convert.ToHexString(SHA256.HashData(stream))==issue.Hash?"设计素材 · 条目一致":"内容有变动 · 保留原件";
    }
}
