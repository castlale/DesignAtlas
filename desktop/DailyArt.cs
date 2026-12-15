using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DesignAtlas;

internal record DailyArt(string Source,string Url,string Caption,string File)
{
    private static readonly JsonSerializerOptions Format=new(JsonSerializerDefaults.Web);
    internal static string DirectoryFor(string root,DailyIssue issue)=>Path.Combine(root,issue.Date,issue.Hash);

    internal static List<DailyArt> Read(string root,DailyIssue issue)
    {
        if(!issue.Verified) return [];
        string path=Path.Combine(DirectoryFor(root,issue),"index.json");
        try
        {
            if(!System.IO.File.Exists(path) || new FileInfo(path).Length>256000) return [];
            var items=JsonSerializer.Deserialize<DailyArt?[]>(System.IO.File.ReadAllBytes(path),Format);
            return (items??[]).OfType<DailyArt>().Where(item=>
                !string.IsNullOrWhiteSpace(item.Caption) && !string.IsNullOrEmpty(item.Source) &&
                item.File!=null && Regex.IsMatch(item.File,@"\A[0-9A-F]{64}\.(jpg|png)\z") &&
                Uri.TryCreate(item.Url,UriKind.Absolute,out var uri) && uri.Scheme is "https" or "http" &&
                uri.UserInfo.Length==0 && !uri.IsLoopback).DistinctBy(item=>(item.Source,item.File)).ToList();
        }
        catch(Exception ex) when(WorkspaceStore.Recoverable(ex)) {return [];}
    }

    internal Picture? Load(string root,DailyIssue issue)
    {
        try
        {
            string path=Path.Combine(DirectoryFor(root,issue),File);
            var info=new FileInfo(path);
            if(!info.Exists || info.Length>16000000 || info.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
            return Pictures.Read(path,Path.GetFileNameWithoutExtension(File));
        }
        catch(Exception ex) when(WorkspaceStore.Recoverable(ex) || ex is FileFormatException or InvalidOperationException)
        {return null;}
    }
}
