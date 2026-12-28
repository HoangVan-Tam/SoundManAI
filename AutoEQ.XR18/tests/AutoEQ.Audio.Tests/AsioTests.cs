using System.Runtime.InteropServices;
using AutoEQ.Application;
using NAudio.Wave;
using NAudio.Wave.Asio;
using Xunit;

namespace AutoEQ.Audio.Tests;

public class AsioTests:IDisposable
{
    const int Frames=128;
    readonly IntPtr[] ports=Enumerable.Range(0,18).Select(_=>Marshal.AllocHGlobal(Frames*4)).ToArray();
    public void Dispose(){foreach(var port in ports)Marshal.FreeHGlobal(port);}
    AsioAudioAvailableEventArgs Block()=>new(ports,[],Frames,AsioSampleType.Int32LSB);

    [Fact]
    public void AllChannelsStayAlignedAcrossRingWrap()
    {
        var q=new AsioQueue(Frames);
        Assert.False(q.Consume((_,_)=>throw new Exception()));
        for(int pass=0;pass<80;pass++)
        {
            for(int ch=0;ch<18;ch++)
            for(int i=0;i<Frames;i++)Marshal.WriteInt32(ports[ch],i*4,(ch-9)*100000000+i*1000+pass);
            q.Push(Block());
            Assert.True(q.Consume((samples,n)=>{
                Assert.Equal(Frames,n);
                for(int ch=0;ch<18;ch++)
                for(int i=0;i<n;i++)
                    Assert.InRange(Math.Abs(samples[i*18+ch]-((ch-9)*100000000+i*1000+pass)/2147483648d),0,1e-6);
            }));
        }
    }

    [Fact]
    public void OverflowAndFormatChangesFailClosed()
    {
        var q=new AsioQueue(Frames);
        Assert.Throws<IOException>(()=>q.Push(new(ports[..17],[],Frames,AsioSampleType.Int32LSB)));
        Assert.Throws<IOException>(()=>q.Push(new(ports,[],Frames/2,AsioSampleType.Int32LSB)));
        Assert.Throws<IOException>(()=>{for(int i=0;i<100;i++)q.Push(Block());});
        Assert.Throws<IOException>(()=>new AsioQueue(0));
    }

    [Fact]
    public void RegisteredXAirCandidateRequiresCorrectFormat()
    {
        var device=new UsbDevice(1,"asio:X-AIR ASIO Driver","X-AIR ASIO Driver",48000,18,18);
        Assert.True(CoreAudioCapture.IsXr18(device));
        Assert.False(CoreAudioCapture.IsXr18(device with{Name="Other",Uid="asio:Other"}));
        Assert.Throws<IOException>(()=>CoreAudioCapture.Check(device with{Rate=44100}));
        Assert.Throws<IOException>(()=>CoreAudioCapture.Check(device with{Inputs=16}));
    }

    [Fact]
    public void InterleaveDoesNotAllocatePerBlock()
    {
        var q=new AsioQueue(Frames);
        var block=Block();
        Action<float[],int> consume=(_,_)=>{};
        q.Push(block);q.Consume(consume);
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<100;i++){q.Push(block);q.Consume(consume);}
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Assert.Equal(0,bytes);
    }
}
