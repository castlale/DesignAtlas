using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace DesignAtlas;

internal static partial class Checks
{
    private sealed class LibraryResponse(bool online):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)
        {
            if(request.Method!=HttpMethod.Get || request.RequestUri?.AbsolutePath!="/api/library/info")
                throw new InvalidOperationException("Expected read-only library check");
            if(!online) throw new HttpRequestException();
            return Task.FromResult(new HttpResponseMessage
                {Content=new StringContent("""{"status":"success","data":{"library":{"path":"other.library"}}}""")});
        }
    }

    private static async Task VerifyDaily(string output,Action<bool,string> require)
    {
        var root=Path.Combine(output,"daily-test-"+Guid.NewGuid().ToString("N"));
        string synced=Directory.CreateDirectory(Path.Combine(root,"daily-synced")).FullName;
        string pending=Directory.CreateDirectory(Path.Combine(root,"daily-pending")).FullName;
        const string day="2026-12-13";
        var body=Path.Combine(synced,"issue.txt");
        File.WriteAllText(body,day+"｜标题\n\n正文");
        string hash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(body)));
        void Record(string target,string date,string blob,string file="issue.txt",string? verified=null)
        {
            var meta=new {source="docs/daily/"+date+".md",txt=file,sha256=hash,verified_sha256=verified??hash,
                status=target==synced?"synced":"pending",blob,eagle_item_id="ID1",eagle_folder_id="F1"};
            File.WriteAllText(Path.Combine(target,date+".json"),JsonSerializer.Serialize(meta));
        }
        Record(synced,day,"a");
        var issue=DailyIssue.Load(root).Single();
        require(issue.Verified && issue.Title=="标题" && issue.Body=="正文","offline verified daily");
        using var wrong=new HttpClient(new LibraryResponse(true));
        using var offline=new HttpClient(new LibraryResponse(false));
        require((await EagleReader.Check(issue,wrong)).Contains("当前库非"),"wrong library blocked before item lookup");
        require((await EagleReader.Check(issue,offline)).Contains("未连接"),"offline Eagle distinct from wrong library");
        require(DailyIssue.Load(root).Single()==issue,"repeated read is idempotent");
        var folder=Directory.CreateDirectory(DailyArt.DirectoryFor(root,issue)).FullName;
        var manifest=Path.Combine(folder,"index.json");
        var image=new DailyArt("https://example.org/work","https://example.org/work.jpg","试图",hash+".jpg");
        File.WriteAllText(manifest,JsonSerializer.Serialize(new[]{image,image,image with {File="../other.jpg"}}));
        require(DailyArt.Read(root,issue).SequenceEqual([image]),"art deduplicated and traversal rejected");
        require(DailyArt.Read(root,issue with {Hash=new string('B',64)}).Count==0,"same-day revision does not inherit old pictures");
        File.WriteAllText(Path.Combine(folder,image.File),"changed");
        require(image.Load(root,issue)==null,"altered illustration withheld");
        File.WriteAllText(manifest,"{");
        require(DailyArt.Read(root,issue).Count==0 && issue.Verified,"broken illustration index preserves verified text");
        File.Copy(body,Path.Combine(pending,"issue.txt"));
        Record(pending,day,"a");
        require(DailyIssue.Load(root).Single()==issue,"stale pending record suppressed");
        Record(pending,day,"b");
        require(DailyIssue.Load(root).Single().State.Contains("修订"),"pending revision preserves verified edition");
        Record(pending,"2026-12-15","c");
        var list=DailyIssue.Load(root);
        require(!list[0].Verified && DailyIssue.MissingBetween(list[0].Date,list[1].Date)==1,"pending body withheld and date gap visible");
        Record(synced,"2026-12-10","d","../issue.txt");
        require(!DailyIssue.Load(root).Last().Verified,"reject daily path traversal");
        Record(synced,"2026-12-09","e",verified:"changed");
        require(DailyIssue.Load(root).Last().State.Contains("回读摘要不符"),"wrong recorded digest blocked");
        File.WriteAllText(Path.Combine(synced,"2026-12-08.json"),"{");
        require(DailyIssue.Load(root).Last().Body.Length==0,"corrupt record isolated");
        File.AppendAllText(body,"变更");
        require(!DailyIssue.Load(root).Any(i=>i.Verified),"changed txt never rendered");
        var item=Directory.CreateDirectory(Path.Combine(root,"images","ID1.info")).FullName;
        var metadata=Path.Combine(item,"metadata.json");
        void Meta(string folder)=>File.WriteAllText(metadata,JsonSerializer.Serialize(new {id="ID1",ext="txt",folders=new[]{folder},isDeleted=false}));
        Meta("F1");
        var target=Path.Combine(item,"item.txt");
        File.Copy(Path.Combine(pending,"issue.txt"),target);
        require(EagleReader.VerifyItem(root,issue).EndsWith("条目一致"),"Eagle file and folder verified");
        Meta("other");
        require(EagleReader.VerifyItem(root,issue).Contains("移出"),"moved Eagle item detected");
        Meta("F1");
        File.WriteAllText(target,"人工修订");
        require(EagleReader.VerifyItem(root,issue).Contains("变动") && File.ReadAllText(target)=="人工修订","manual edit preserved");
    }
}
