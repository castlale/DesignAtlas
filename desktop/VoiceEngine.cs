using System.IO;
using System.Security.Cryptography;
using SherpaOnnx;

namespace DesignAtlas;

internal sealed class VoiceEngine : IDisposable
{
    internal const int Rate=16000;
    internal const int MaxSeconds=120;
    private readonly OfflineRecognizer model;
    internal static bool Present(string folder)=>File.Exists(Path.Combine(folder,"model.int8.onnx")) &&
        File.Exists(Path.Combine(folder,"tokens.txt"));

    internal VoiceEngine(string folder,int threads=3)
    {
        string Verify(string name,string sha)
        {
            var path=Path.Combine(folder,name);
            using var file=File.OpenRead(path);
            if(Convert.ToHexString(SHA256.HashData(file))!=sha)
                throw new InvalidDataException("语音模型校验失败，请重新安装语音包。");
            return path;
        }
        var config=new OfflineRecognizerConfig();
        config.ModelConfig.SenseVoice.Model=Verify("model.int8.onnx","C71F0CE00BEC95B07744E116345E33D8CBBE08CEF896382CF907BF4B51A2CD51");
        config.ModelConfig.Tokens=Verify("tokens.txt","F449EB28DC567533D7FA59BE34E2ABCA8784F771850C78A47FB731A31429A1DC");
        config.ModelConfig.SenseVoice.Language="auto";
        config.ModelConfig.SenseVoice.UseInverseTextNormalization=1;
        config.ModelConfig.Provider="cpu";
        config.ModelConfig.NumThreads=threads;
        model=new OfflineRecognizer(config);
    }

    // Keep each segment below SenseVoice's single-utterance limit. Prefer the quietest pause.
    internal string Decode(float[] audio,CancellationToken cancel=default)
    {
        var text=new System.Text.StringBuilder();
        int start=0;
        while(start<audio.Length)
        {
            cancel.ThrowIfCancellationRequested();
            int end=audio.Length;
            if(end-start>26*Rate)
            {
                double best=double.MaxValue;
                for(int p=start+17*Rate;p<start+24*Rate;p+=320)
                {
                    double sum=0;
                    for(int i=p-960;i<p+960;i++) sum+=audio[i]*audio[i];
                    if(sum<=best){end=p;best=sum;}
                }
            }
            var clip=audio.AsSpan(start,end-start);
            start=end;
            if(clip.Length<Rate/4 || !clip.ContainsAnyExceptInRange(-0.001f,0.001f)) continue;
            using var stream=model.CreateStream();
            stream.AcceptWaveform(Rate,clip.ToArray());
            model.Decode(stream);
            string result=stream.Result.Text.Trim();
            if(result.Any(char.IsLetterOrDigit))text.Append(result);
        }
        return text.ToString();
    }
    public void Dispose()=>model.Dispose();
}
