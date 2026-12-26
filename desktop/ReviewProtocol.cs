using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DesignAtlas;

// The bridge is the only writer of decisions. Desktop edits remain local until Submit.
internal sealed partial class ReviewExchange
{
    private sealed record ResultRef(string? Id,string? File=null,string? Digest=null);
    private sealed record Projection(string Phase,string? Revision,string? Digest,string? Channel,
        Reply? Reply,ResultRef? Result,bool Conflict,Reply? Alternate=null,string? Id=null,string? AlternateChannel=null,
        DateTimeOffset? UpdatedAt=null,DateTimeOffset? ClaimedAt=null);
    private sealed record CommandResult(string Status,string? Revision,bool Wake=false);
    private sealed record LocalDraft(string? BaseRevision,Reply Data);

    private Projection? current;
    private string? draftBase;
    private string? submissionId;

    internal bool Modern=>Round.Protocol==2;
    internal bool Whole=>Modern && Round.Kind is "single" or "deck";
    internal string Phase {get;private set;}="open";
    internal string? Channel=>current?.Channel;
    internal bool Conflict=>current?.Conflict==true || current?.Phase=="conflict";
    internal string? ResultId=>current?.Result?.Id;
    internal bool StaleDraft=>Modern && Edited && draftBase!=Revision;
    internal bool CanWithdraw=>Modern && !Conflict && Revision!=null &&
        Phase is "submitted" or "queued" or "claimed" or "running" or "failed" or "unknown";

    private sealed record FileCheck(string Hint,long Size=-1,DateTime Modified=default);
    private Task<FileCheck>? checking;
    private FileCheck? checkedFile;
    private DateTime nextCheck;

    internal string ProgressHint
    {
        get
        {
            List<string> lines=[];
            if(current?.UpdatedAt is {} updated) lines.Add($"最近更新　{updated.ToLocalTime():yyyy-MM-dd HH:mm:ss}");
            if(current?.ClaimedAt is {} claimed) lines.Add($"原对话领取　{claimed.ToLocalTime():yyyy-MM-dd HH:mm:ss}");
            if(current?.Result is {File:{Length:>0} path} result)
            {
                lines.Add("本地成品记录　"+path);
                if(result.Digest is {Length:64} digest && digest.All(Uri.IsHexDigit))
                {
                    lines.Add("记录的 SHA-256　"+digest);
                    if(checking is {IsCompleted:true})
                    {
                        checkedFile=checking.IsCompletedSuccessfully?checking.Result:new FileCheck("暂时无法核对文件");
                        checking=null;
                        nextCheck=DateTime.UtcNow.AddSeconds(3);
                    }
                    if(checking==null && DateTime.UtcNow>=nextCheck)
                    {
                        var previous=checkedFile;
                        checking=Task.Run(()=>CheckFile(path,digest,previous));
                    }
                    lines.Add(checkedFile?.Hint??"正在后台核对文件");
                }
                else lines.Add("缺少有效的文件摘要，无法核对");
            }
            return string.Join("\n",lines);
        }
    }

    // Only inspect regular files on local drives. A receipt is historical, not a live link.
    private static FileCheck CheckFile(string path,string digest,FileCheck? previous)
    {
        try
        {
            if(!Path.IsPathFullyQualified(path) || !char.IsAsciiLetter(path[0]) || path.IndexOf(':',2)>=0 ||
               new DriveInfo(path[..3]).DriveType is not (DriveType.Fixed or DriveType.Removable))
                return new("仅记录路径，未核对文件");
            var file=new FileInfo(path);
            Stack<DirectoryInfo> directories=[];
            for(var dir=file.Directory;dir!=null;dir=dir.Parent) directories.Push(dir);
            foreach(var dir in directories)
                if(!dir.Exists || dir.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    return new("目录缺失或不是普通本地目录，未核对文件");
            if(!file.Exists) return new("文件已移动、缺失或无法访问");
            if(file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return new("跳过链接文件，未核对内容");
            long size=file.Length;
            var modified=file.LastWriteTimeUtc;
            if(previous?.Size==size && previous.Modified==modified) return previous;
            using var stream=new FileStream(file.FullName,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            var hash=Convert.ToHexString(SHA256.HashData(stream));
            file.Refresh();
            if(!file.Exists || size!=file.Length || modified!=file.LastWriteTimeUtc)
                return new("文件在核对时发生变化，等待重新核对");
            string outcome=hash.Equals(digest,StringComparison.OrdinalIgnoreCase)?"与记录一致":"与记录不符，文件已变化";
            return new($"上次核对　{DateTime.Now:yyyy-MM-dd HH:mm:ss}　{outcome}",size,modified);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return new("当前无法读取文件，未核对内容"); }
    }

    internal string? CurrentSummary
    {
        get
        {
            if(current?.Reply is not {} data) return null;
            string source=Channel=="chat"?"原对话":"选稿";
            string alternate=current.AlternateChannel switch {"chat"=>"（原对话）","atlas"=>"（选稿）",_=>""};
            return $"{source} · {Summary(data)}"+
                (current.Alternate is {} other?$"\n待核对{alternate} · {Summary(other)}":"");
        }
    }

    private string Summary(Reply data)
    {
        string action=data.Intent switch
        {
            "discuss"=>"先讨论","explore"=>"重新探索","finalize"=>"确认定稿",_=>"修改并继续"
        };
        List<string> parts=[action];
        if(!string.IsNullOrWhiteSpace(data.Feedback)) parts.Add(data.Feedback);
        foreach(var (c,i) in data.Choices.Select((c,i)=>(c,i)))
        {
            if(c.Decision!="open")
            {
                string group=Round.Variants[i].Group??$"{i+1:00}";
                string item=(c.Decision=="keep"?"已选 ":"否决 ")+group;
                if(!parts.Contains(item)) parts.Add(item);
            }
            if(!string.IsNullOrWhiteSpace(c.Feedback)) parts.Add($"图 {i+1} {c.Feedback}");
            foreach(var m in c.Marks) parts.Add($"图 {i+1} {(m.Kind=="keep"?"保留":"修改")} {m.Feedback}");
        }
        return string.Join(" · ",parts);
    }

    private static void CheckRequest(Round r)
    {
        if(!Guid.TryParseExact(r.Work,"N",out _) || string.IsNullOrWhiteSpace(r.Question) ||
           r.Kind is not ("single" or "deck" or "options") || r.Source is not (null or "ppt" or "general") ||
           r.Variants.Any(v=>v.Notes==null || v.Pages?.Any(p=>p==null || p.Page<1 ||
               p.X<0 || p.Y<0 || p.W<=0 || p.H<=0 || p.X+p.W>1.00001 || p.Y+p.H>1.00001)==true))
            throw new InvalidDataException("作品信息或页码定位不完整。");
    }

    internal void SetDecision(int index,string decision)
    {
        if(decision is not ("keep" or "open" or "reject"))
            throw new InvalidDataException("不能识别这个选择。");
        string? group=Round.Variants[index].Group;
        for(int i=0;i<Choices.Length;i++)
            if(i==index || Whole || Modern && group!=null && Round.Variants[i].Group==group)
                Choices[i]=Choices[i] with {Decision=decision,Marks=!Modern && decision=="reject"?[]:Choices[i].Marks};
    }

    private static string DisplayPhase(string folder,Projection state)
    {
        if(state.Revision!=null && !Guid.TryParseExact(state.Revision,"N",out _))
            throw new InvalidDataException("提交修订号无效。");
        if(state.Channel=="atlas" && state.Phase=="submitted" && state.Revision is {} revision)
        {
            // A crash between the DB commit and launch leaves no sender. Offer manual retry only.
            if(File.Exists(Path.Combine(folder,$"start-failed-{revision}")) ||
               File.GetLastWriteTimeUtc(Path.Combine(folder,"state.json"))<DateTime.UtcNow.AddSeconds(-20) &&
               !File.Exists(Path.Combine(folder,$"sender-{revision}.lock")) &&
               !File.Exists(Path.Combine(folder,$"wake-{revision}.json")) &&
               !File.Exists(Path.Combine(folder,$"dispatch-{revision}")))
                return "failed";
        }
        // turn/completed is neither a result nor a license to run the same work again.
        if(state.Channel=="atlas" && state.Phase is "running" or "claimed")
        {
            string transport=Path.Combine(folder,$"wake-{state.Revision}.json");
            if(File.Exists(transport) && Read<Wake>(transport).State is "ended" or "unknown")
                return "unknown";
        }
        return state.Phase;
    }

    internal static string ReadPhase(string folder)=>DisplayPhase(folder,Read<Projection>(Path.Combine(folder,"state.json")));

    private string ModernState()
    {
        string label=Phase switch
        {
            "open"=>"等待决定",
            "submitted"=>"本机已提交",
            "queued"=>"已排队，等待原对话",
            "claimed"=>"原对话已领取",
            "running"=>"正在处理",
            "review"=>"新稿可查看",
            "done"=>"处理结束，查看原对话",
            "delivered"=>"已本地交付",
            "failed"=>"连接失败，可重试",
            "withdrawn"=>"已撤回",
            "conflict"=>"决定冲突，等待核对",
            _=>"结果待核实，未重复发送"
        };
        if(Channel=="chat") label="聊天 · "+label;
        if(StaleDraft) return "决定已更新，本地草稿保留   /   "+label;
        return Edited ? Revision==null?"草稿已保存，尚未发送":"草稿未发送   /   "+label : label;
    }

    private void LoadModern()
    {
        Intent="";
        RefreshState();
        string path=Path.Combine(Folder,"draft.json");
        if(!File.Exists(path)) return;
        var draft=Read<LocalDraft>(path);
        if(draft.Data==null || draft.BaseRevision!=null && !Guid.TryParseExact(draft.BaseRevision,"N",out _))
            throw new InvalidDataException("本地草稿的基准版本无效。");
        if(draft.Data.Revision==Revision) return; // app closed after commit, before removing draft
        ApplyReply(draft.Data,true);
        draftBase=draft.BaseRevision;
        submissionId=draft.Data.Revision;
        Edited=true;
    }

    internal bool RefreshState()
    {
        if(!Modern) return false;
        var next=Read<Projection>(Path.Combine(Folder,"state.json"));
        if(next.Id!=null && next.Id!=Round.Id || next.Reply?.Revision!=next.Revision ||
           next.Result?.Id is {} result && !Guid.TryParseExact(result,"N",out _))
            throw new InvalidDataException("已提交的决定与轮次不匹配。");
        string phase=DisplayPhase(Folder,next);
        if(next.Result!=current?.Result || next.Revision!=Revision)
        {
            checking=null;
            checkedFile=null;
            nextCheck=default;
        }
        bool changed=next.Revision!=Revision || phase!=Phase ||
            next.Result!=current?.Result || next.UpdatedAt!=current?.UpdatedAt || next.ClaimedAt!=current?.ClaimedAt ||
            next.Digest!=current?.Digest || next.Conflict!=current?.Conflict ||
            next.Alternate?.Revision!=current?.Alternate?.Revision;
        if(changed)
        {
            if(next.Alternate!=null) ValidateReply(next.Alternate);
            if(next.Reply!=null)
            {
                if(Edited) ValidateReply(next.Reply);
                else ApplyReply(next.Reply);
            }
        }
        Revision=next.Revision;
        Phase=phase;
        current=next;
        return changed;
    }

    internal void RebaseDraft()
    {
        if(!Modern || !Edited) return;
        string? seen=Revision;
        RefreshState();
        if(Revision!=seen) throw new InvalidDataException("决定刚有更新，请核对后再处理草稿。");
        draftBase=seen;
        PersistModern(false);
    }

    internal void DiscardDraft()
    {
        if(!Modern || !Edited) return;
        RefreshState();
        if(current?.Reply is {} active) ApplyReply(active);
        else
        {
            Choices=Round.Variants.Select(v=>new Choice(v.Hash,"open",[])).ToArray();
            Feedback=Intent="";
        }
        ClearDraft();
    }

    private void ClearDraft()
    {
        Edited=false;
        submissionId=draftBase=null;
        File.Delete(Path.Combine(Folder,"draft.json"));
    }

    internal void Withdraw()
    {
        if(!CanWithdraw) throw new InvalidDataException("这条决定不能撤回。");
        CommandResult result=InvokeReview(["withdraw",Round.Id,"--channel","atlas","--revision",Revision!]);
        RefreshState();
        if(result.Status!="withdrawn") throw new InvalidDataException("撤回结果待核对，请勿重复提交。");
    }

    private void PersistModern(bool confirm)
    {
        if(confirm && Retry && current?.Reply?.Intent==Intent)
        {
            StartModernWake();
            return;
        }
        if(!Edited) draftBase=Revision;
        Edited=true;
        if(confirm && Whole && Intent=="finalize") SetDecision(0,"keep");
        if(!confirm || submissionId==null) submissionId=Guid.NewGuid().ToString("N");
        var draft=new Reply(Round.Id,submissionId,Choices,Intent,Feedback);
        Write("draft.json",new LocalDraft(draftBase,draft));
        if(!confirm) return;

        List<string> args=["submit",Round.Id,"--channel","atlas"];
        if(draftBase!=null) args.AddRange(["--base",draftBase]);
        CommandResult result;
        try { result=InvokeReview(args,draft); }
        catch(IOException)
        {
            RefreshState();
            throw;
        }
        RefreshState();
        if(result.Status!="submitted" || Revision!=result.Revision || current?.Reply==null || Conflict)
            throw new InvalidDataException("决定已变化，请先核对，未重复发送。");
        ApplyReply(current.Reply);
        try { ClearDraft(); }
        finally
        {
            if(result.Wake && Channel=="atlas" && Phase=="submitted") StartModernWake();
        }
    }

    private static string PythonPath()
    {
        // The app sandbox may redirect LocalApplicationData without redirecting the user profile.
        var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach(string home in new[]{local,Path.Combine(profile,"AppData","Local")})
        {
            if(!Path.IsPathFullyQualified(home)) continue;
            string path=Path.Combine(home,"Programs","Python","Python313","python.exe");
            if(File.Exists(path)) return path;
        }
        throw new FileNotFoundException("未找到 Python 3.13，尚未连接原对话。");
    }

    private static ProcessStartInfo Script(string file)
    {
        string path=Path.Combine(AppContext.BaseDirectory,file);
        if(!File.Exists(path)) throw new FileNotFoundException($"未找到 {file}，请检查程序安装目录。");
        return new ProcessStartInfo(PythonPath()){UseShellExecute=false,CreateNoWindow=true,
            WorkingDirectory=AppContext.BaseDirectory,ArgumentList={"-E","-s","-B","-X","utf8",path}};
    }

    private CommandResult InvokeReview(IEnumerable<string> args,Reply? input=null)
    {
        var info=Script("review.py");
        info.RedirectStandardInput=info.RedirectStandardOutput=info.RedirectStandardError=true;
        info.StandardInputEncoding=new UTF8Encoding(false);
        info.StandardOutputEncoding=info.StandardErrorEncoding=Encoding.UTF8;
        info.ArgumentList.Add("--root");
        info.ArgumentList.Add(Path.GetFullPath(Path.GetDirectoryName(Folder)!));
        foreach(string arg in args) info.ArgumentList.Add(arg);
        using var child=new Process{StartInfo=info};
        try
        {
            if(!child.Start()) throw new IOException("无法启动本机选稿桥接。");
            var stdout=child.StandardOutput.ReadToEndAsync();
            var stderr=child.StandardError.ReadToEndAsync();
            var stdin=WriteInput(child.StandardInput,input);
            var exit=child.WaitForExitAsync();
            Task.WhenAll(stdout,stderr,stdin,exit).WaitAsync(TimeSpan.FromSeconds(12)).GetAwaiter().GetResult();
            if(child.ExitCode!=0)
                throw new IOException(string.IsNullOrWhiteSpace(stderr.Result)?"提交失败，请检查原对话和本地状态。":stderr.Result.Trim());
            return JsonSerializer.Deserialize<CommandResult>(stdout.Result,Format) ??
                throw new InvalidDataException("未收到选稿确认，请先核实结果。");
        }
        catch(TimeoutException e)
        {
            try { child.Kill(true); }
            catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            throw new IOException("选稿桥接超时，请先核实状态再继续。",e);
        }
        catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        { throw new IOException("无法连接本机选稿桥接。",ex); }
    }

    private static async Task WriteInput(StreamWriter writer,Reply? input)
    {
        using(writer)
            if(input!=null) await writer.WriteAsync(JsonSerializer.Serialize(input,Format)).ConfigureAwait(false);
    }

    private void StartModernWake()
    {
#if !DEBUG
        var package=Directory.GetParent(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
        string failed=Path.Combine(Folder,$"start-failed-{Revision}");
        try
        {
            if(package?.Name!=".local" || !string.Equals(Path.GetFullPath(Folder),
                Path.Combine(package.FullName,"reviews-v2",Round.Id),StringComparison.OrdinalIgnoreCase))
                throw new IOException("隔离目录不会自动发送，请在原对话核实。");
            var info=Script("wake.py");
            foreach(var arg in new[]{"--v2",Round.Id,Revision!,ThreadId!}) info.ArgumentList.Add(arg);
            using var child=Process.Start(info) ?? throw new IOException("未能启动唤醒进程。");
        }
        catch(Exception ex) when(ex is IOException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Phase="failed";
            Write(Path.GetFileName(failed),new {Revision});
            throw new IOException("决定已保存，但未能自动接续。可重试连接。",ex);
        }
        File.Delete(failed);
#endif
    }
}
