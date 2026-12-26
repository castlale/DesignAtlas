#if DEBUG
using System.IO;
using System.Diagnostics;
using NAudio.Wave;
using NAudio.CoreAudioApi;
namespace DesignAtlas;
internal static class VoiceBench
{
    internal static int Device(string dest)
    {
        try
        {
            using var device=WasapiCapture.GetDefaultCaptureDevice();
            using var client=device.AudioClient;
            client.Initialize(NAudio.CoreAudioApi.AudioClientShareMode.Shared,
                NAudio.CoreAudioApi.AudioClientStreamFlags.AutoConvertPcm | NAudio.CoreAudioApi.AudioClientStreamFlags.SrcDefaultQuality,
                500000,0,new WaveFormat(16000,16,1),Guid.Empty);
            File.WriteAllText(dest,$"WASAPI default endpoint ready. Buffer {client.BufferSize} frames. Capture not started.");
            return 0;
        }
        catch(Exception e){File.WriteAllText(dest,e.ToString());return 1;}
    }

    internal static float[] Read(string path)
    {
        using var file=new WaveFileReader(path);
        if(file.WaveFormat.SampleRate!=16000 || file.WaveFormat.Channels!=1 || file.WaveFormat.BitsPerSample!=16)
            throw new InvalidDataException(path);
        var audio=new float[file.Length/2];
        var count=file.ToSampleProvider().Read(audio,0,audio.Length);
        if(count!=audio.Length)throw new EndOfStreamException();
        return audio;
    }
    internal static int Run(string folder,int threads)
    {
        using var log=new StreamWriter(Path.Combine(folder,"logs",$"bench{threads}.tsv")){AutoFlush=true};
        try
        {
            var sw=Stopwatch.StartNew();
            using var engine=new VoiceEngine(Path.Combine(folder,"model"),threads);
            log.WriteLine($"load\t{sw.Elapsed.TotalMilliseconds:F2}");
            foreach(var group in new[]{"design","real"})
            foreach(var line in File.ReadAllLines(Path.Combine(folder,"audio",group+".tsv")))
            {
                var parts=line.Split('\t');
                float[] data=Read(Path.Combine(folder,"audio",parts[0]+".wav"));
                sw.Restart();
                var text=engine.Decode(data);
                log.WriteLine($"{parts[0]}\t{data.Length/16000.0:F3}\t{sw.Elapsed.TotalMilliseconds:F2}\t{parts[1]}\t{text}");
            }
            var ten=Read(Path.Combine(folder,"audio","design17.wav"));
            Array.Resize(ref ten,160000);
            for(int i=0;i<20;i++)
            {
                sw.Restart();
                var text=engine.Decode(ten);
                log.WriteLine($"ten{i}\t10\t{sw.Elapsed.TotalMilliseconds:F2}\t-\t{text}");
            }
            var longData=new[]{"design15","design16","design17","design18"}.SelectMany(id=>Read(Path.Combine(folder,"audio",id+".wav"))).ToArray();
            sw.Restart();
            var full=engine.Decode(longData);
            log.WriteLine($"long\t{longData.Length/16000.0:F3}\t{sw.Elapsed.TotalMilliseconds:F2}\t-\t{full}");
            if(engine.Decode(new float[16000]).Length!=0)throw new Exception("silence");
            return 0;
        }
        catch(Exception e){log.WriteLine(e);return 1;}
    }
}
#endif
