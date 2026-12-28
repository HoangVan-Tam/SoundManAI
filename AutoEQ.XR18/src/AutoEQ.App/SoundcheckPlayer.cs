using AutoEQ.XR18;
using SDL2;
using System.Runtime.InteropServices;

namespace AutoEQ.App;

internal sealed class SoundcheckPlayer:IDisposable
{
    readonly SoundcheckRecording recording;
    public AutoEQ.Audio.GainMonitor Gains {get;}=new();
    readonly CancellationTokenSource stop=new();
    readonly Task pump;
    long seek=-1,position;
    public long Position=>Interlocked.Read(ref position);
    public long Length=>recording.Frames;
    public IReadOnlyList<string> Labels=>recording.Labels;
    public volatile SoundcheckMix Mix;
    public volatile string Studio="";
    public volatile string Passage="Chờ tín hiệu";
    public volatile bool Playing,Processed;
    public volatile string? Error;
    public volatile double[] Peaks=new double[18];

    public SoundcheckPlayer(SoundcheckRecording source,SoundcheckMix mix)
    {
        recording=source;
        Mix=mix;
        pump=Task.Run(Pump);
    }
    public void Seek(long frame)=>Interlocked.Exchange(ref seek,Math.Clamp(frame,0,Length));

    uint Open()
    {
        if(SDL.SDL_InitSubSystem(SDL.SDL_INIT_AUDIO)!=0)throw new IOException(SDL.SDL_GetError());
        var format=new SDL.SDL_AudioSpec{freq=SoundcheckRecording.Rate,channels=2,format=SDL.AUDIO_F32SYS,samples=512};
        var id=SDL.SDL_OpenAudioDevice(null,0,ref format,out _,0);
        if(id==0)
        {
            var error=SDL.SDL_GetError();
            SDL.SDL_QuitSubSystem(SDL.SDL_INIT_AUDIO);
            throw new IOException(error);
        }
        return id;
    }
    void Pump()
    {
        uint device=0;
        var renderer=new SoundcheckRenderer(true);
        var input=new float[SoundcheckRecording.Block*recording.Channels];
        var output=new float[SoundcheckRecording.Block*2];
        var pin=GCHandle.Alloc(output,GCHandleType.Pinned);
        bool running=false;
        var maxima=new double[18];
        int blocks=0;
        try
        {
            while(!stop.IsCancellationRequested)
            {
                long frame=Interlocked.Exchange(ref seek,-1);
                if(frame>=0)
                {
                    if(device!=0)SDL.SDL_ClearQueuedAudio(device);
                    recording.Seek(frame);
                    Gains.Reset();
                    Interlocked.Exchange(ref position,frame);
                    renderer=new(true);
                    Studio="";
                    Passage="Chờ tín hiệu";
                    blocks=0;
                    Array.Clear(maxima);
                    Peaks=new double[18];
                }
                bool play=Playing;
                if(play!=running)
                {
                    if(device==0)device=Open();
                    SDL.SDL_PauseAudioDevice(device,play?0:1);
                    running=play;
                }
                if(!running){stop.Token.WaitHandle.WaitOne(12);continue;}
                if(SDL.SDL_GetAudioDeviceStatus(device)==SDL.SDL_AudioStatus.SDL_AUDIO_STOPPED)
                    throw new IOException("Thiết bị phát đã dừng.");
                uint queued=SDL.SDL_GetQueuedAudioSize(device)/8;
                Interlocked.Exchange(ref position,Math.Max(0,recording.Position-queued));
                if(queued>=3072){stop.Token.WaitHandle.WaitOne(4);continue;}
                int n=recording.Read(input);
                if(n==0)
                {
                    if(queued>0){stop.Token.WaitHandle.WaitOne(4);continue;}
                    Playing=false;
                    Peaks=new double[18];
                    continue;
                }
                int channels=recording.Channels;
                for(int i=0;i<n;i++)
                for(int ch=0;ch<Math.Min(channels,16);ch++)
                    maxima[ch]=Math.Max(maxima[ch],Math.Abs(input[i*channels+ch]));
                Gains.Add(input.AsSpan(0,n*channels),channels);
                renderer.Render(input.AsSpan(0,n*channels),channels,output.AsSpan(0,n*2),Mix,Processed);
                Passage=renderer.Passage.Label+(Processed?$" • Bù mức {renderer.Passage.TrimDb:F1} dB • Đệm khi hát {renderer.DuckDb:F1} dB":" • Bản gốc");
                Studio=Processed?((renderer.Loudness is double l?$"Ước tính {l:F1} LUFS • Bù bài {renderer.SongTrim:F1} dB   ":"")+renderer.Report):"";
                Gains.ObserveMain(20*Math.Log10(Math.Max(1e-6,renderer.MainPeak)));
                for(int i=0;i<n;i++)
                {
                    maxima[16]=Math.Max(maxima[16],Math.Abs(output[i*2]));
                    maxima[17]=Math.Max(maxima[17],Math.Abs(output[i*2+1]));
                }
                if(++blocks==6 || recording.Position==recording.Frames)
                {
                    Peaks=maxima;
                    maxima=new double[18];
                    blocks=0;
                }
                if(SDL.SDL_QueueAudio(device,pin.AddrOfPinnedObject(),(uint)(n*8))!=0)
                    throw new IOException(SDL.SDL_GetError());
            }
        }
        catch(Exception e){Error=e.Message;Playing=false;}
        finally
        {
            if(device!=0)
            {
                SDL.SDL_ClearQueuedAudio(device);
                SDL.SDL_CloseAudioDevice(device);
                SDL.SDL_QuitSubSystem(SDL.SDL_INIT_AUDIO);
            }
            pin.Free();
            recording.Dispose();
        }
    }
    public void Dispose()
    {
        stop.Cancel();
        pump.GetAwaiter().GetResult();
        stop.Dispose();
    }
}
