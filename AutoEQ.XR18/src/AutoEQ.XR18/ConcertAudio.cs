using System.Buffers;
using System.Threading.Channels;
using NAudio.Wave;

namespace AutoEQ.XR18;

// The capture thread copies into a bounded queue. A disk stall cannot block feedback detection.
public sealed class ConcertAudio : IAsyncDisposable
{
    const int Count=18,Rate=48000;
    readonly Channel<(float[] data,int frames)> queue=Channel.CreateBounded<(float[],int)>(128);
    readonly Task writer;
    public readonly string DirectoryName;
    public long Frames {get;private set;}
    public string? Error=>Volatile.Read(ref error);
    string? error;
    public ConcertAudio(string parent)
    {
        DirectoryName=Path.Combine(parent,$"SoundMan-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(DirectoryName);
        writer=Task.Run(Write);
    }
    public void Push(float[] samples,int frames)
    {
        if(Error!=null || frames==0)return;
        if(frames<0 || frames>samples.Length/Count){Fail("Khối USB không hợp lệ.");return;}
        var copy=ArrayPool<float>.Shared.Rent(frames*Count);
        samples.AsSpan(0,frames*Count).CopyTo(copy);
        if(queue.Writer.TryWrite((copy,frames)))return;
        ArrayPool<float>.Shared.Return(copy);
        Fail("Đĩa chậm hoặc phiên đã đóng. Dừng ghi để tránh mất đồng bộ.");
    }
    void Fail(string reason){Interlocked.CompareExchange(ref error,reason,null);queue.Writer.TryComplete();}
    async Task Write()
    {
        WaveFileWriter? output=null;
        int part=0,remaining=0;
        try
        {
            await foreach(var (data,frames) in queue.Reader.ReadAllAsync())
            {
                try
                {
                    for(int offset=0;offset<frames;)
                    {
                        if(remaining==0)
                        {
                            output?.Dispose();
                            output=new(Path.Combine(DirectoryName,$"USB-{++part:0000}.wav"),WaveFormat.CreateIeeeFloatWaveFormat(Rate,Count));
                            remaining=Rate*300;
                        }
                        int n=Math.Min(frames-offset,remaining);
                        output!.WriteSamples(data,offset*Count,n*Count);
                        remaining-=n;offset+=n;Frames+=n;
                    }
                }
                finally{ArrayPool<float>.Shared.Return(data);}
            }
        }
        catch(Exception ex){Fail(ex.Message);}
        finally
        {
            try{output?.Dispose();}catch(Exception ex){Fail(ex.Message);}
            while(queue.Reader.TryRead(out var block))ArrayPool<float>.Shared.Return(block.data);
        }
    }
    public async ValueTask DisposeAsync(){queue.Writer.TryComplete();await writer;}

    public static void Export(string[][] parts,string destination,SoundcheckMix mix,bool processed,CancellationToken token)
    {
        if(parts.Length==0)throw new IOException("Chưa chọn bản thu.");
        string temp=destination+"."+Guid.NewGuid()+".part";
        try
        {
            var renderer=new SoundcheckRenderer(true);
            float[] input=new float[SoundcheckRecording.Block*Count],output=new float[SoundcheckRecording.Block*2];
            using(var file=new WaveFileWriter(temp,new WaveFormat(Rate,16,2)))
            {
                int channels=0;
                foreach(var files in parts)
                {
                    using var source=new SoundcheckRecording(files);
                    if(channels!=0 && channels!=source.Channels)throw new IOException("Các phần không cùng số kênh.");
                    channels=source.Channels;
                    if(file.Length+4*source.Frames>uint.MaxValue-1024)throw new IOException("WAV vượt 4 GB. Hãy xuất từng phần.");
                    int n;
                    while((n=source.Read(input))>0)
                    {
                        token.ThrowIfCancellationRequested();
                        renderer.Render(input.AsSpan(0,n*channels),channels,output.AsSpan(0,n*2),mix,processed);
                        file.WriteSamples(output,0,n*2);
                    }
                }
            }
            token.ThrowIfCancellationRequested();
            File.Move(temp,destination);
        }
        finally{File.Delete(temp);}
    }
}
