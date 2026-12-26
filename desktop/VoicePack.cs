using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;

namespace DesignAtlas;

internal static class VoicePack
{
    private const string Package="sherpa-onnx-sense-voice-zh-en-ja-ko-yue-int8-2024-07-17";
    private const string ArchiveHash="7D1EFA2138A65B0B488DF37F8B89E3D91A60676E416F515B952358D83DFD347E";
    private const long Size=163002883;
    internal static string Folder
    {
        get
        {
            string local=Path.Combine(AppContext.BaseDirectory,"voice");
            return VoiceEngine.Present(local)?local:Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),"DesignAtlas","voice",Package);
        }
    }

    internal static async Task Install(string target,IProgress<int> progress,CancellationToken cancel)
    {
        string stage=target+"-"+Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(stage);
        try
        {
            string path=Path.Combine(stage,"voice.tar.bz2");
            using var http=new HttpClient();
            using var response=await http.GetAsync("https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/"+Package+".tar.bz2",
                HttpCompletionOption.ResponseHeadersRead,cancel);
            response.EnsureSuccessStatusCode();
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] chunk=new byte[81920];
            long received=0;
            int last=-1;
            await using(var file=File.Create(path))
            await using(var source=await response.Content.ReadAsStreamAsync(cancel))
            {
                int n;
                while((n=await source.ReadAsync(chunk,cancel))>0)
                {
                    received+=n;
                    if(received>Size)throw new InvalidDataException("语音包长度异常。");
                    hash.AppendData(chunk,0,n);
                    await file.WriteAsync(chunk.AsMemory(0,n),cancel);
                    int current=(int)(received*100/Size);
                    if(current!=last)progress.Report(last=current);
                }
            }
            if(received!=Size || Convert.ToHexString(hash.GetHashAndReset())!=ArchiveHash)
                throw new InvalidDataException("下载不完整或校验失败，请重试。");
            var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"tar.exe")){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=stage,
                ArgumentList={"-xf",path,Package+"/model.int8.onnx",Package+"/tokens.txt",Package+"/LICENSE"}};
            using var process=Process.Start(info)??throw new IOException("无法解压语音包。");
            try{await process.WaitForExitAsync(cancel);}
            catch(OperationCanceledException){if(!process.HasExited)process.Kill();await process.WaitForExitAsync();throw;}
            var folder=Path.Combine(stage,Package);
            if(process.ExitCode!=0 || !VoiceEngine.Present(folder))throw new InvalidDataException("语音包解压失败。");
            cancel.ThrowIfCancellationRequested();
            if(!VoiceEngine.Present(target))Directory.Move(folder,target);
        }
        finally
        {
            try{Directory.Delete(stage,true);}
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){}
        }
    }
}
