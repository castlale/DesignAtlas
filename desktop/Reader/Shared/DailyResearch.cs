using System.Globalization;
using System.IO;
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

    internal static List<DailyIssue> Load(string root,bool includePending=true)
    {
        var result=new Dictionary<string,DailyIssue>();
        foreach(string kind in new[]{"synced","pending"})
        {
            if(!includePending && kind=="pending") continue;
            var directory=Path.Combine(root,"daily-"+kind);
            if(!Directory.Exists(directory)) continue;
            if(File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint)) continue;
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
        if(File.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint) || new FileInfo(file).Length>1_000_000)
            return new(date,"记录路径或大小异常");
        using var json=JsonDocument.Parse(File.ReadAllBytes(file));
        string Get(string key)=>json.RootElement.TryGetProperty(key,out var value)?value.GetString()??"":"";
        string name=Get("txt"), blob=Get("blob");
        if(Get("source")!=$"docs/daily/{date}.md" || Get("status")!=kind ||
            Path.GetFileName(name)!=name || name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
            !name.EndsWith(".txt",StringComparison.OrdinalIgnoreCase)) return new(date,"记录与日期不符");
        var path=Path.Combine(Path.GetDirectoryName(file)!,name);
        if(!File.Exists(path)) return new(date,"正文缺失");
        if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint) || new FileInfo(path).Length>2_000_000)
            return new(date,"正文路径或大小异常");
        var bytes=File.ReadAllBytes(path);
        string hash=Convert.ToHexString(SHA256.HashData(bytes));
        if(!hash.Equals(Get("sha256"),StringComparison.OrdinalIgnoreCase)) return new(date,"正文摘要不符");
        if(kind=="synced" && !hash.Equals(Get("verified_sha256"),StringComparison.OrdinalIgnoreCase))
            return new(date,"回读摘要不符");
        var parts=new UTF8Encoding(false,true).GetString(bytes).TrimStart('\uFEFF').Split('\n',2);
        if(parts.Length!=2 || !parts[0].StartsWith(date,StringComparison.Ordinal) || string.IsNullOrWhiteSpace(parts[1]))
            return new(date,"正文格式或日期异常");
        // A matching staging hash alone is not a verified receipt.
        if(kind=="pending") return new(date,"本机已暂存 · 等待核验",Blob:blob);
        string title=parts[0][date.Length..].Trim(' ','\r','|','｜','·','—');
        return new(date,"正文已核验",title,parts[1].Trim(),hash,Get("eagle_item_id"),
            Get("eagle_folder_id"),Get("verified_at"),blob);
    }
}
