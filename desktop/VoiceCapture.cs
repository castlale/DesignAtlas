using NAudio.Wave;
using NAudio.CoreAudioApi;

namespace DesignAtlas;

// The audio callback runs off the UI thread. Only read the recording after RecordingStopped.
internal sealed class VoiceCapture : IDisposable
{
    private readonly WasapiCapture? input;
    private readonly TaskCompletionSource<float[]> done=new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly float[] samples=new float[VoiceEngine.Rate*VoiceEngine.MaxSeconds];
    private volatile int count;
    private volatile float peak;
    internal float Peak=>peak;
    internal Task<float[]> Finished=>done.Task;
    internal bool Full=>count>=samples.Length;

    internal VoiceCapture()
    {
        using var device=WasapiCapture.GetDefaultCaptureDevice();
        input=new WasapiCapture(device,false,50){WaveFormat=new WaveFormat(VoiceEngine.Rate,16,1)};
        input.DataAvailable+=(_,e)=>Append(e.Buffer.AsSpan(0,e.BytesRecorded));
        input.RecordingStopped+=(_,e)=>{
            if(e.Exception!=null)done.TrySetException(e.Exception);
            else done.TrySetResult(samples[..count]);
        };
    }

    private void Append(ReadOnlySpan<byte> buffer)
    {
        float max=0;
        int pos=count;
        foreach(short s in System.Runtime.InteropServices.MemoryMarshal.Cast<byte,short>(buffer))
        {
            if(pos>=samples.Length)break;
            float value=s/32768f;
            samples[pos++]=value;
            max=Math.Max(max,Math.Abs(value));
        }
        peak=max;
        count=pos;
    }

#if DEBUG
    internal VoiceCapture(float[] testAudio)
    {
        short[] pcm=Array.ConvertAll(testAudio,x=>(short)(x*32768));
        Append(System.Runtime.InteropServices.MemoryMarshal.AsBytes(pcm.AsSpan()));
        peak=testAudio.Max(Math.Abs);
    }
#endif
    internal void Start()=>input?.StartRecording();
    internal void Stop()
    {
        if(input==null)done.TrySetResult(samples[..count]);
        else if(!done.Task.IsCompleted)input.StopRecording();
    }
    public void Dispose()=>input?.Dispose();
}
