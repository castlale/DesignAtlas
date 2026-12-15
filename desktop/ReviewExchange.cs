using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace DesignAtlas;

internal record ReviewSource(string Id,string Name,string Author,string Year,string Url,string Note,string Use,string Image);
internal record ReviewNotes(string Heading,string Reason,string Tradeoff,ReviewSource[] Refs,string? Compare=null,string? Label=null);
internal record PreviewFile(string File,string Title,string Hash,ReviewNotes? Notes=null);
internal record Round(string Id,string Project,string Edition,PreviewFile[] Variants,string? Parent=null,string? ParentRevision=null);
internal record Mark(string Kind,double X,double Y,double W,double H);
internal record Choice(string Hash,string Decision,List<Mark> Marks);
internal record Reply(string Id,string Revision,Choice[] Choices);
internal record Receipt(string Revision);
internal record Listener(long Until);
internal record Origin(string Thread);
internal record Wake(string State,int Pid=0);

internal sealed class ReviewExchange
{
    private static readonly JsonSerializerOptions Format=new(JsonSerializerDefaults.Web){WriteIndented=true};
    internal Round Round {get;}
    internal Picture[] Pictures {get;}
    internal Choice[] Choices {get;}
    internal string Folder {get;}
    internal string? Revision {get;private set;}
    internal bool Edited {get;private set;}
    internal string? ThreadId {get;}
    internal bool Linked=>ThreadId!=null;

    internal static Round ReadRequest(string file)
    {
        var request=Read<Round>(file);
        if(request.Variants==null || request.Variants.Length is <1 or >12 ||
           request.Id!=Path.GetFileName(Path.GetDirectoryName(file)) || !Guid.TryParseExact(request.Id,"N",out _) ||
           request.Variants.Any(v=>v==null || string.IsNullOrEmpty(v.File) || Path.GetFileName(v.File)!=v.File ||
               v.Hash?.Length!=64 || string.IsNullOrEmpty(v.Title)))
            throw new InvalidDataException("评审清单内容不完整。");
        foreach(var v in request.Variants)
            if(v.Notes is {} n && (string.IsNullOrWhiteSpace(n.Heading) || string.IsNullOrWhiteSpace(n.Reason) ||
                string.IsNullOrWhiteSpace(n.Tradeoff) || n.Refs==null || n.Refs.Length>4 ||
                n.Refs.Any(r=>r==null || string.IsNullOrWhiteSpace(r.Id) || string.IsNullOrWhiteSpace(r.Use))))
                throw new InvalidDataException("选稿说明内容不完整。");
        return request;
    }

    internal ReviewExchange(string root,Round round)
    {
        Round=round;
        Folder=Path.Combine(root,round.Id);
        var origin=Path.Combine(Folder,"origin.json");
        if(File.Exists(origin))
        {
            ThreadId=Read<Origin>(origin).Thread;
            if(!Guid.TryParseExact(ThreadId,"D",out _)) throw new InvalidDataException("发稿对话编号无效。");
        }
        Pictures=round.Variants.Select(v=>DesignAtlas.Pictures.Read(Path.Combine(Folder,v.File),v.Hash)).ToArray();
        var draft=Path.Combine(Folder,"draft.json");
        var reply=Path.Combine(Folder,"reply.json");
        Choices=round.Variants.Select(v=>new Choice(v.Hash,"open",[])).ToArray();
        if(File.Exists(reply) || File.Exists(draft))
        {
            var last=File.Exists(reply)?Read<Reply>(reply):null;
            Revision=last?.Revision;
            if(last!=null && !Guid.TryParseExact(Revision,"N",out _)) throw new InvalidDataException("修订号无效。");
            var data=File.Exists(draft)?Read<Reply>(draft):last!;
            Edited=last==null || data.Revision!=last.Revision;
            if(data.Id!=round.Id || data.Choices==null ||
                data.Choices.Any(c=>c==null || c.Marks==null || c.Decision is not ("open" or "keep" or "reject") ||
                    c.Marks.Any(m=>m==null || m.Kind is not ("keep" or "change") || m.X<0 || m.Y<0 ||
                        m.W<=0 || m.H<=0 || m.X+m.W>1.00001 || m.Y+m.H>1.00001)) ||
                !data.Choices.Select(c=>c.Hash).SequenceEqual(Choices.Select(c=>c.Hash)))
                throw new InvalidDataException("选择和预览版本不符，已停止加载。");
            Choices=data.Choices;
        }
        Write("opened.json",new {round.Id});
    }

    internal string State()
    {
        if(Linked)
        {
            if(Edited || Revision==null) return "确认后由原对话制作下一版";
            return WakeState() switch
            {
                "failed"=>"未能连接   /   可重试",
                "read"=>"原对话已读取选择",
                "running"=>"Codex 正在制作下一版",
                "done"=>"本轮已结束   /   尚未收到新稿",
                "stopped"=>"制作中断   /   请检查原对话",
                "unknown"=>"发送结果待核实   /   未重复发送",
                "busy" or "waiting"=>"等待原对话空闲",
                _=>"正在连接原对话…"
            };
        }
        var signal=Path.Combine(Folder,"listening.json");
        var live=File.Exists(signal) && IsListening(signal);
        if(Edited) return live?"Codex 等待中   /   尚未确认":"本地草稿   /   尚未确认";
        if(Revision==null) return live?"Codex 等待中   /   请选择":"预览已送达   /   确认后留待 Codex 读取";
        var ack=Path.Combine(Folder,"received.json");
        return File.Exists(ack) && Read<Receipt>(ack).Revision==Revision
            ?"Codex 已读取本轮选择":"决定已写回   /   等待 Codex 读取";
    }

    internal Picture? Evidence(string? name,int limit)
    {
        if(name==null || !System.Text.RegularExpressions.Regex.IsMatch(name,@"\A[A-F0-9]{64}\.(jpg|png)\z")) return null;
        try
        {
            var file=new FileInfo(Path.Combine(Folder,name));
            if(!file.Exists || file.Length>16_000_000 || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
            return DesignAtlas.Pictures.Read(file.FullName,name[..64],limit);
        }
        catch(Exception e) when(WorkspaceStore.Recoverable(e) || e is InvalidOperationException) {return null;}
    }

    private static bool IsListening(string path)
    {
        try { return Read<Listener>(path).Until>DateTimeOffset.UtcNow.ToUnixTimeSeconds(); }
        catch(IOException) {return false;}
    }

    private string WakeState()
    {
        var path=Path.Combine(Folder,$"wake-{Revision}.json");
        if(!File.Exists(path)) return "failed";
        var job=Read<Wake>(path);
        if(job.State is "waiting" or "connecting" or "sending" or "running" or "busy")
        {
            if(job.Pid==0 && File.GetLastWriteTimeUtc(path)>DateTime.UtcNow.AddSeconds(-10)) return job.State;
            try {if(job.Pid>0){using var worker=Process.GetProcessById(job.Pid); if(!worker.HasExited) return job.State;}}
            catch(ArgumentException) { }
            return File.Exists(Path.Combine(Folder,$"dispatch-{Revision}"))?"unknown":"failed";
        }
        return job.State;
    }

    internal bool Retry=>Linked && !Edited && Revision!=null && WakeState()=="failed";

    private void StartWake()
    {
        var path=$"wake-{Revision}.json";
        if(File.Exists(Path.Combine(Folder,$"dispatch-{Revision}"))) return;
        Write(path,new Wake("connecting"));
        try
        {
            var python=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Programs","Python","Python313","python.exe");
            var info=new ProcessStartInfo(python){UseShellExecute=false,CreateNoWindow=true,
                WorkingDirectory=AppContext.BaseDirectory,ArgumentList={"-E","-s","-B","-X","utf8"}};
#if DEBUG
            info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory,"test_wake.py"));
            info.ArgumentList.Add(Path.GetFullPath(Folder));
#else
            info.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory,"wake.py"));
            info.ArgumentList.Add(Round.Id);
#endif
            info.ArgumentList.Add(Revision!);
            info.ArgumentList.Add(ThreadId!);
            using var process=Process.Start(info);
        }
        catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        { Write(path,new Wake("failed")); }
    }

    internal void Persist(bool confirm)
    {
        if(confirm && Revision!=null)
        {
            var previous=Read<Reply>(Path.Combine(Folder,"reply.json"));
            if(JsonSerializer.Serialize(previous.Choices,Format)==JsonSerializer.Serialize(Choices,Format))
            {
                Write("draft.json",previous);
                Edited=false;
                if(Retry) StartWake();
                return;
            }
        }
        Edited=true;
        var reply=new Reply(Round.Id,Guid.NewGuid().ToString("N"),Choices);
        Write("draft.json",reply);
        if(!confirm) return;
        Write("reply.json",reply);
        Revision=reply.Revision;
        Edited=false;
        if(Linked) StartWake();
    }

    private static T Read<T>(string file) => JsonSerializer.Deserialize<T>(File.ReadAllText(file),Format)
        ?? throw new InvalidDataException("空评审文件。");

    private void Write(string name,object data)
    {
        var path=Path.Combine(Folder,name);
        var tmp=Path.Combine(Folder,Guid.NewGuid().ToString("N")+".tmp");
        try
        {
            File.WriteAllText(tmp,JsonSerializer.Serialize(data,Format));
            File.Move(tmp,path,true);
        }
        finally { if(File.Exists(tmp)) File.Delete(tmp); }
    }
}
