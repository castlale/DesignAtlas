using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace DesignAtlas;

internal record ReviewSource(string Id,string Name,string Author,string Year,string Url,string Note,string Use,string Image);
internal record ReviewNotes(string Heading,string Reason,string Tradeoff,ReviewSource[] Refs,string? Compare=null,string? Label=null);
internal record PageRect(int Page,double X,double Y,double W,double H);
internal record PreviewFile(string File,string Title,string Hash,ReviewNotes? Notes=null,string? Group=null,PageRect[]? Pages=null);
internal record Round(string Id,string Project,string Edition,PreviewFile[] Variants,string? Parent=null,string? ParentRevision=null,
    int Protocol=1,string? Work=null,string? Question=null,string? Kind=null,string? Source=null,string? Artifact=null);
internal record Mark(string Kind,double X,double Y,double W,double H,string Feedback="");
internal record Choice(string Hash,string Decision,List<Mark> Marks,string Feedback="");
internal record Reply(string Id,string Revision,Choice[] Choices,string Intent="revise",string Feedback="");
internal record Receipt(string Revision);
internal record Listener(long Until);
internal record Origin(string Thread);
internal record Wake(string State,int Pid=0);

internal sealed partial class ReviewExchange
{
    private static readonly JsonSerializerOptions Format=new(JsonSerializerDefaults.Web){WriteIndented=true};
    internal Round Round {get;}
    internal Picture[] Pictures {get;}
    internal Choice[] Choices {get;private set;}
    internal string Feedback {get; set;}="";
    internal string Intent {get; set;}="revise";
    internal string ActionName=>Intent switch
    {
        "discuss"=>"先讨论", "explore"=>"重新探索", "finalize"=>"确认定稿",
        ""=>"选择下一步",
        _=>!Modern && Choices.All(c=>c.Decision=="reject")?"重新探索":"修改并继续"
    };
    internal string? Blocked=>BlockedFor(Intent);
    internal string? BlockedFor(string intent)=>intent switch
    {
        _ when StaleDraft=>"有更新的决定，请先核对当前意见与本地草稿。",
        ""=>"请选择下一步。",
        "explore" when Choices.Any(c=>c.Decision=="keep")=>"重新探索前先取消整稿选择。可框选要保留的细节。",
        "finalize" when !Whole && !Choices.Any(c=>c.Decision=="keep")=>"先点「选这版」，指定定稿。",
        "finalize" when Whole && Choices.Any(c=>c.Decision=="reject")=>"请先取消整稿否决。",
        "finalize" when Choices.Any(c=>c.Marks.Any(m=>m.Kind=="change"))=>"还有待修改框，请先处理或选择修改并继续。",
        "revise" when string.IsNullOrWhiteSpace(Feedback) && Choices.All(c=>c.Decision=="open" &&
            c.Marks.Count==0 && string.IsNullOrWhiteSpace(c.Feedback))=>"写下意见、选择一稿或框选局部即可发送。",
        _=>null
    };
    internal string Folder {get;}
    internal string? Revision {get;private set;}
    internal bool Edited {get;private set;}
    internal string? ThreadId {get;}
    internal bool Linked=>ThreadId!=null;

    internal static Round ReadRequest(string file)
    {
        var request=Read<Round>(file);
        if(request.Protocol is not (1 or 2) || request.Variants==null || request.Variants.Length is <1 or >12 ||
           request.Id!=Path.GetFileName(Path.GetDirectoryName(file)) || !Guid.TryParseExact(request.Id,"N",out _) ||
           request.Variants.Any(v=>v==null || string.IsNullOrEmpty(v.File) || Path.GetFileName(v.File)!=v.File ||
               v.Hash?.Length!=64 || string.IsNullOrEmpty(v.Title)))
            throw new InvalidDataException("评审清单内容不完整。");
        foreach(var v in request.Variants)
            if(v.Notes is {} n && (string.IsNullOrWhiteSpace(n.Heading) || string.IsNullOrWhiteSpace(n.Reason) ||
                string.IsNullOrWhiteSpace(n.Tradeoff) || n.Refs==null || n.Refs.Length>4 ||
                n.Refs.Any(r=>r==null || string.IsNullOrWhiteSpace(r.Id) || string.IsNullOrWhiteSpace(r.Use))))
                throw new InvalidDataException("选稿说明内容不完整。");
        if(request.Protocol==2) CheckRequest(request);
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
        if(Modern && ThreadId==null) throw new InvalidDataException("新版稿件未绑定原对话。");
        Pictures=round.Variants.Select(v=>DesignAtlas.Pictures.Read(Path.Combine(Folder,v.File),v.Hash)).ToArray();
        var draft=Path.Combine(Folder,"draft.json");
        var reply=Path.Combine(Folder,"reply.json");
        Choices=round.Variants.Select(v=>new Choice(v.Hash,"open",[])).ToArray();
        if(Modern)
        {
            LoadModern();
            return;
        }
        if(File.Exists(reply) || File.Exists(draft))
        {
            var last=File.Exists(reply)?Read<Reply>(reply):null;
            Revision=last?.Revision;
            if(last!=null && !Guid.TryParseExact(Revision,"N",out _)) throw new InvalidDataException("修订号无效。");
            var data=File.Exists(draft)?Read<Reply>(draft):last!;
            Edited=last==null || data.Revision!=last.Revision;
            ApplyReply(data);
        }
    }

    private void ValidateReply(Reply data,bool draft=false)
    {
        if(Modern && !Guid.TryParseExact(data.Revision,"N",out _) || data.Id!=Round.Id || data.Choices==null ||
            data.Choices.Any(c=>c==null || c.Marks==null || c.Decision is not ("open" or "keep" or "reject") ||
                c.Marks.Any(m=>m==null || m.Kind is not ("keep" or "change") || m.X<0 || m.Y<0 ||
                    m.W<=0 || m.H<=0 || m.X+m.W>1.00001 || m.Y+m.H>1.00001)) ||
            !data.Choices.Select(c=>c.Hash).SequenceEqual(Round.Variants.Select(v=>v.Hash)))
            throw new InvalidDataException("选择和预览版本不符，已停止加载。");
        static bool Bad(string? value,int max)=>value==null || value.Length>max || value.Contains('\0');
        if(data.Intent is not ("revise" or "explore" or "discuss" or "finalize") && !(Modern && draft && data.Intent=="") ||
            Bad(data.Feedback,4000) || data.Choices.Any(c=>Bad(c.Feedback,2000) ||
                (!Modern && c.Decision=="reject" && c.Marks.Count!=0) || c.Marks.Any(m=>Bad(m.Feedback,1000))))
            throw new InvalidDataException("反馈记录无效，已停止加载。");
    }

    private void ApplyReply(Reply data,bool draft=false)
    {
        ValidateReply(data,draft);
        Intent=data.Intent;
        Feedback=data.Feedback;
        Choices=data.Choices.Select(c=>c with {Marks=[..c.Marks]}).ToArray();
    }

    internal void MarkOpened()=>Write("opened.json",new {Round.Id});

    internal string State()
    {
        if(Modern) return ModernState();
        if(Linked)
        {
            if(Edited || Revision==null) return Edited?"已存草稿   /   尚未发送":"发送至原 Codex 对话";
            return WakeState() switch
            {
                "failed"=>"未能连接   /   可重试",
                "read"=>"原对话已读取反馈",
                "running"=>Intent switch {"discuss"=>"Codex 正在回复","finalize"=>"正在处理定稿",_=>"Codex 正在制作下一版"},
                "done"=>Intent is "discuss" or "finalize"?"本轮已结束   /   查看原对话":"本轮已结束   /   尚未收到新稿",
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

    internal bool Retry=>Linked && !Edited && Revision!=null &&
        (Modern ? Channel=="atlas" && !Conflict && Phase=="failed" && !File.Exists(Path.Combine(Folder,$"dispatch-{Revision}"))
                : WakeState()=="failed");

    private void StartWake()
    {
        var path=$"wake-{Revision}.json";
        if(File.Exists(Path.Combine(Folder,$"dispatch-{Revision}"))) return;
        Write(path,new Wake("connecting"));
        try
        {
            var info=new ProcessStartInfo(PythonPath()){UseShellExecute=false,CreateNoWindow=true,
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
        catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        { Write(path,new Wake("failed")); }
    }

    internal void Persist(bool confirm)
    {
        if(confirm && Blocked is {} error)throw new InvalidDataException(error);
        if(Modern) { PersistModern(confirm); return; }
        if(confirm && Revision!=null)
        {
            var previous=Read<Reply>(Path.Combine(Folder,"reply.json"));
            if(previous.Intent==Intent && previous.Feedback==Feedback &&
                JsonSerializer.Serialize(previous.Choices,Format)==JsonSerializer.Serialize(Choices,Format))
            {
                Write("draft.json",Read<JsonElement>(Path.Combine(Folder,"reply.json")));
                Edited=false;
                if(Retry) StartWake();
                return;
            }
        }
        Edited=true;
        var reply=new Reply(Round.Id,Guid.NewGuid().ToString("N"),Choices,Intent,Feedback);
        Write("draft.json",reply);
        if(!confirm) return;
        Write("reply.json",reply);
        Revision=reply.Revision;
        Edited=false;
        if(Linked) StartWake();
    }

    private static T Read<T>(string file)
    {
        // The worker replaces this status file atomically even while the reader is polling.
        using var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete);
        using var reader=new StreamReader(input);
        return JsonSerializer.Deserialize<T>(reader.ReadToEnd(),Format)
            ?? throw new InvalidDataException("空评审文件。");
    }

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
