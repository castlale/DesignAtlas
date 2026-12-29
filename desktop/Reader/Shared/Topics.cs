using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DesignAtlas;

internal record Topic(string Code,string Title,string Summary,string Article,string Html,string Version,List<Study> Works)
{
    internal string Layout {get;init;}="";
    internal List<string> Palette {get;}=[];
    internal Dictionary<string,System.Windows.Rect> Details {get;init;}=[];
    internal static byte[] Verified(string file,int limit)
    {
        var info=new FileInfo(file);
        if(info.Length>limit || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException();
        var bytes=File.ReadAllBytes(file);
        if(Convert.ToHexString(SHA256.HashData(bytes))!=Path.GetFileNameWithoutExtension(file))
            throw new InvalidDataException("专题内容已变更");
        return bytes;
    }

    internal static Topic Read(string dir,int category,string version)
    {
        if(!Regex.IsMatch(version,@"\A[A-F0-9]{64}\z")) throw new InvalidDataException();
        using var json=JsonDocument.Parse(Verified(Path.Combine(dir,version+".json"),5_000_000));
        static string Get(JsonElement element,string key)
        {
            if(element.ValueKind!=JsonValueKind.Object || !element.TryGetProperty(key,out var value) ||
                value.ValueKind!=JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
                throw new InvalidDataException();
            return value.GetString()!;
        }
        var root=json.RootElement;
        string code=Get(root,"id"), html=Get(root,"html");
        if(code!=Path.GetFileName(dir) || !Regex.IsMatch(html,@"\A[A-F0-9]{64}\.html\z") ||
            !root.TryGetProperty("works",out var items) || items.ValueKind!=JsonValueKind.Array || items.GetArrayLength()==0)
            throw new InvalidDataException();
        var works=new List<Study>();
        var topic=new Topic(code,Get(root,"title"),Get(root,"summary"),Get(root,"article"),Path.Combine(dir,html),version,works)
            { Layout=root.TryGetProperty("presentation",out _)?Get(root,"presentation"):"" };
        if(root.TryGetProperty("palette",out var palette))
        {
            if(palette.ValueKind!=JsonValueKind.Array || palette.GetArrayLength() is <1 or >4) throw new InvalidDataException();
            foreach(var sample in palette.EnumerateArray())
            {
                if(sample.ValueKind!=JsonValueKind.String || sample.GetString() is not string hex ||
                    !Regex.IsMatch(hex,@"\A#[0-9a-fA-F]{6}\z")) throw new InvalidDataException();
                topic.Palette.Add(hex);
            }
        }
        var seen=new HashSet<string>();
        foreach(var row in items.EnumerateArray())
        {
            string id=Get(row,"id"), url=Get(row,"url");
            if(!Regex.IsMatch(id,@"\A[a-z0-9][a-z0-9-]{0,47}\z") || !seen.Add(id) ||
                !Uri.TryCreate(url,UriKind.Absolute,out var uri) || uri.Scheme!="https" || uri.IsLoopback || uri.UserInfo!="")
                throw new InvalidDataException();
            string? asset=null;
            if(row.TryGetProperty("image",out _))
            {
                string name=Get(row,"image");
                if(!Regex.IsMatch(name,@"\A[A-F0-9]{64}\.(jpg|png)\z")) throw new InvalidDataException();
                asset=Path.Combine(dir,name);
            }
            works.Add(new Study(code+"/"+id,Get(row,"name"),Get(row,"title"),Get(row,"author"),Get(row,"year"),
                Get(row,"note"),Get(row,"tip"),url,null,category,works.Count+1,asset));
            if(row.TryGetProperty("focus",out var focus))
            {
                if(focus.ValueKind!=JsonValueKind.Array || focus.GetArrayLength()!=4) throw new InvalidDataException();
                var v=focus.EnumerateArray().Select(n=>n.ValueKind==JsonValueKind.Number && n.TryGetInt32(out var i)?i:-1).ToArray();
                if(v.Any(n=>n is <0 or >100) || v[2]<5 || v[3]<5 || v[0]+v[2]>100 || v[1]+v[3]>100)
                    throw new InvalidDataException();
                topic.Details.Add(works[^1].Id,new System.Windows.Rect(v[0]/100d,v[1]/100d,v[2]/100d,v[3]/100d));
            }
        }
        return topic;
    }
}

internal partial class LocalLibrary
{
    internal string TopicRoot {get;init;}=Path.Combine(root,"topics");
    internal readonly SortedDictionary<int,Topic> Topics=[];
    internal int TopicErrors {get;private set;}

    internal bool ReloadTopics()
    {
        var next=new SortedDictionary<int,Topic>();
        int errors=0;
        try
        {
            if(Directory.Exists(TopicRoot) && !File.GetAttributes(TopicRoot).HasFlag(FileAttributes.ReparsePoint))
            foreach(var dir in Directory.GetDirectories(TopicRoot))
            {
                string code=Path.GetFileName(dir);
                if(!Regex.IsMatch(code,@"\A[0-9L][0-9]{2}\z")) continue;
                if(FinalReadingsOnly && code[0]=='L') continue;
                int id=code[0]=='L'?1000+int.Parse(code[1..]):int.Parse(code);
                if(id<3) continue;
                Topics.TryGetValue(id,out var previous);
                try
                {
                    if(File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
                    var pointer=new FileInfo(Path.Combine(dir,"current"));
                    if(pointer.Length!=64 || pointer.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
                    var version=File.ReadAllText(pointer.FullName);
                    next[id]=previous?.Version==version?previous:Topic.Read(dir,id,version);
                }
                catch(Exception e) when(LocalMedia.Recoverable(e))
                {
                    errors++;
                    if(previous!=null) next[id]=previous;
                }
            }
        }
        catch(Exception e) when(LocalMedia.Recoverable(e)) {TopicErrors=1;return false;}
        if(errors==TopicErrors && Topics.SequenceEqual(next)) return false;
        TopicErrors=errors;
        Works.RemoveAll(w=>w.Category>=3);
        Topics.Clear();
        foreach(var (id,topic) in next)
        {
            Topics.Add(id,topic);
            Works.AddRange(topic.Works);
        }
        return true;
    }
}
