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
        catch(Exception e) when(LocalMedia.Recoverable(e) || e is InvalidOperationException) {return null;}
    }
}

internal partial class LocalLibrary(string root)
{
    internal string Root => root;
    internal bool FinalReadingsOnly { get; init; }
    internal readonly List<Study> Works=[];
    internal List<DailyIssue> Issues {get;private set;}=[];
    internal string ArtRoot=>Path.Combine(root,"daily-art");
    internal bool DailyError {get;private set;}

    internal void ReloadDaily()
    {
        try { Issues=DailyIssue.Load(root,includePending:!FinalReadingsOnly);DailyError=false; }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { DailyError=true; }
    }
    internal int Skipped;

    private void TryRead(Action read)
    {
        try { read(); }
        catch(Exception ex) when (LocalMedia.Recoverable(ex) || ex is KeyNotFoundException or
            InvalidOperationException or FileFormatException) { Skipped++; }
    }
    // Reading research never requires the project's review or preference files.
    internal void LoadResearch()
    {
        if(!Directory.Exists(root)) return;
        foreach(bool memphis in new[]{true,false})
        {
            string file=Path.Combine(root,memphis?"m-data.json":"data.json");
            if(!File.Exists(file)) continue;
            TryRead(()=>
            {
                var info=new FileInfo(file);
                if(info.Length>5_000_000 || info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidDataException();
                using var json=JsonDocument.Parse(File.ReadAllText(file));
                int n=0;
                foreach(var data in json.RootElement.EnumerateArray())
                {
                    ++n;
                    TryRead(()=>
                    {
                        string id=(memphis?"m-ref":"")+n.ToString("00");
                        string Get(string key)=>data.GetProperty(key).GetString()??"";
                        var image=new FileInfo(Path.Combine(root,id+".jpg"));
                        if(image.Length>16_000_000 || image.Attributes.HasFlag(FileAttributes.ReparsePoint))
                            throw new InvalidDataException();
                        Works.Add(new Study(id,Get("name"),Get("title"),Get("author"),Get("year"),
                        Get("note"),Get("tip"),Get("url"),Pictures.Read(image.FullName),memphis?1:0,n));
                    });
                }
            });
        }
        ReloadTopics();
        ReloadDaily();
    }
}
