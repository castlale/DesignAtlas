using System.IO;
using System.Text.Json;

namespace DesignAtlas;

internal record Study(string Id,string Name,string Title,string Author,string Year,string Note,
    string Tip,string Url,Picture? Picture,int Category,int Number,string? Asset=null)
{
    internal Picture? Photo(int limit=2560)
    {
        if(Asset==null) return Picture;
        try
        {
            var file=new FileInfo(Asset);
            if(!file.Exists || file.Length>16_000_000 || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
            return Pictures.Read(Asset,Path.GetFileNameWithoutExtension(Asset),limit);
        }
        catch(Exception e) when(WorkspaceStore.Recoverable(e) || e is InvalidOperationException) {return null;}
    }
}

internal partial class LocalLibrary(string root)
{
    internal string Root => root;
    internal readonly List<Study> Works=[];
    internal List<DailyIssue> Issues {get;private set;}=[];
    internal string ArtRoot=>Path.Combine(root,"daily-art");
    internal bool DailyError {get;private set;}

    internal void ReloadDaily()
    {
        try { Issues=DailyIssue.Load(root);DailyError=false; }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { DailyError=true; }
    }
    internal readonly List<(string Title,string Body)> Observations=[];
    internal string Review="";
    internal Picture? Cover;
    internal int Skipped;

    private void TryRead(Action read)
    {
        try { read(); }
        catch(Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
            KeyNotFoundException or InvalidOperationException or NotSupportedException or ArgumentException or
            System.Runtime.InteropServices.COMException) { Skipped++; }
    }
    internal void Load()
    {
        if(!Directory.Exists(root)) return;
        foreach(bool memphis in new[]{true,false})
        {
            string file=Path.Combine(root,memphis?"m-data.json":"data.json");
            if(!File.Exists(file)) continue;
            TryRead(()=>
            {
                using var json=JsonDocument.Parse(File.ReadAllText(file));
                int n=0;
                foreach(var data in json.RootElement.EnumerateArray())
                {
                    ++n;
                    TryRead(()=>
                    {
                        string id=(memphis?"m-ref":"")+n.ToString("00");
                        string Get(string key)=>data.GetProperty(key).GetString()??"";
                        Works.Add(new Study(id,Get("name"),Get("title"),Get("author"),Get("year"),
                        Get("note"),Get("tip"),Get("url"),Pictures.Read(Path.Combine(root,id+".jpg")),memphis?1:0,n));
                    });
                }
            });
        }
        ReloadTopics();
        ReloadDaily();
        string summary=Path.Combine(root,"招新试排","复盘摘要.txt");
        if(File.Exists(summary)) TryRead(()=>Review=File.ReadAllText(summary));
        string cover=Path.Combine(root,"复盘","final.jpg");
        if(File.Exists(cover)) TryRead(()=>Cover=Pictures.Read(cover));
        foreach(var (file,keys) in new[]{("审美记忆.md",new[]{"判断","边界"}),("反例库.md",new[]{"原因","修正","边界"})})
        {
            var path=Path.Combine(root,"复盘",file);
            if(!File.Exists(path)) continue;
            TryRead(()=>
            {
                foreach(var section in File.ReadAllText(path).ReplaceLineEndings("\n").Split("\n## ").Skip(1))
                {
                    var lines=section.Split('\n');
                    var body=lines.Skip(1).Where(l=>keys.Any(k=>l.StartsWith("**"+k+"**"))).Select(l=>l.Replace("**",""));
                    Observations.Add((lines[0],string.Join("\n",body)));
                }
            });
        }
    }
}
