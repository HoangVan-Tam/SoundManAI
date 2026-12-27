using AutoEQ.Application;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Xunit;

namespace AutoEQ.Calibration.Tests;

public sealed class CommissionTests:IDisposable
{
    private static readonly UsbDevice Usb=new(4,"uid","XR18",48000,18,18);
    private readonly string folder=Directory.CreateTempSubdirectory("xr18-bench-").FullName;
    private readonly Mixer mixer=new("127.0.0.1","Fixture","XR18","1.20");
    public void Dispose()=>Directory.Delete(folder,true);

    private sealed class Audio(params int[] ports):IAudioCapture
    {
        public UsbDevice[] Discover()=>[Usb];
        public Task MonitorAsync(UsbDevice device,int channel,ISpectrumAnalyzer analyzer,IProgress<MeterReading> progress,CancellationToken token)
        {
            var samples=new float[480*18];
            foreach(var port in ports)
                for (int i=0;i<480;i++) samples[i*18+port-1]=(float)(.1*Math.Sin(i*Math.PI/24));
            for (int i=0;i<310;i++)
            {
                token.ThrowIfCancellationRequested();
                analyzer.Add(samples,18,channel-1);
                progress.Report(new([],0,0,0,0));
            }
            throw new InvalidOperationException("Probe failed to stop");
        }
    }

    [Fact]
    public async Task CaptureRejectsSilenceLeakageAndWrongPort()
    {
        var quiet=await InputProbe.Capture(new Audio(),Usb,default);
        var signal=await InputProbe.Capture(new Audio(16),Usb,default);
        var leak=await InputProbe.Capture(new Audio(16,17),Usb,default);
        Assert.Equal(144000,signal.Frames);
        Assert.Equal(-23.0103,signal.Rms[15],3);
        Assert.Equal("Đã xác nhận tín hiệu riêng",InputProbe.Compare(quiet,signal,16).Outcome);
        Assert.Equal("Sai ánh xạ cổng",InputProbe.Compare(quiet,signal,17).Outcome);
        Assert.StartsWith("Chưa rõ",InputProbe.Compare(quiet,leak,16).Outcome);
        Assert.StartsWith("Mức tăng quá nhỏ",InputProbe.Compare(quiet,quiet,16).Outcome);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>InputProbe.Capture(new Audio(),Usb,new(true)));
        await Assert.ThrowsAsync<IOException>(()=>InputProbe.Capture(new Audio(),Usb with {Rate=44100},default));
    }

    [Fact]
    public void PhysicalUnitsMustIndependentlyAgree()
    {
        Peq f=new(2000,-2,4);
        Assert.True(DeskProbe.Matches(new(2010,-2.05,3.98),f));
        Assert.False(DeskProbe.Matches(new(2000,-2,.75),f));
        Assert.False(DeskProbe.Matches(new(2000,2,4),f));
        Assert.False(DeskProbe.Matches(new(200,-2,4),f));
    }

    private sealed class Wire(SpeakerPath path):IEqWire
    {
        public EqState State=new(new EqProtocol(path).Keys.ToDictionary(k=>k,k=>k switch
        {
            "mode" or EqProtocol.Link=>0f,"on"=>1f,"1/g"=>.7f,
            _ when k.EndsWith("/type")=>2f,_=>.5f
        }));
        public List<string> Writes=[];
        public bool Interrupt;
        public Task Identify(CancellationToken token) {token.ThrowIfCancellationRequested();return Task.CompletedTask;}
        public Task<float> Read(string key,CancellationToken token)=>Task.FromResult(State.Values[key]);
        public Task Write(string key,float value,CancellationToken token)
        {
            Writes.Add(key);
            State.Values[key]=value;
            if(Interrupt) throw new TimeoutException();
            return Task.CompletedTask;
        }
    }

    [Theory]
    [InlineData(SpeakerPath.MainLR)]
    [InlineData(SpeakerPath.SubBus1)]
    public async Task OnlyFlatBandChangesAndEndsWithExactRestore(SpeakerPath path)
    {
        var wire=new Wire(path);
        var probe=new DeskProbe(new(mixer,path,folder,wire),path);
        var baseline=await probe.ReadStable(default);
        Assert.Empty(wire.Writes);
        var plan=await probe.Review(baseline,1,default);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>probe.Trial(plan,false,_=>Task.CompletedTask,default,default));
        Assert.Empty(wire.Writes);
        foreach(int n in new[]{1,2})
        {
            using var cancel=new CancellationTokenSource();
            plan=await probe.Review(baseline,n,default);
            var result=await probe.Trial(plan,true,t=>
            {
                Assert.True(DeskProbe.Matches(plan.Requested,wire.State.Band(2)));
                if(n==2) cancel.Cancel();
                return Task.CompletedTask;
            },cancel.Token,default);
            Assert.True(baseline.Same(result.Restored));
            Assert.True(baseline.Same(wire.State));
        }
        Assert.All(wire.Writes,key=>Assert.Contains(key,new[]{"2/f","2/q","2/g"}));
    }

    [Fact]
    public async Task PartialTrialRequiresExplicitRecovery()
    {
        var path=SpeakerPath.MainLR;
        var wire=new Wire(path){Interrupt=true};
        var probe=new DeskProbe(new(mixer,path,folder,wire),path);
        var baseline=await probe.ReadStable(default);
        var plan=await probe.Review(baseline,1,default);
        await Assert.ThrowsAsync<TimeoutException>(()=>probe.Trial(plan,true,_=>Task.CompletedTask,default,default));
        Assert.True(probe.Pending);
        Assert.Single(wire.Writes);
        var recovered=new EqController(mixer,path,folder,wire);
        wire.Interrupt=false;
        var rollback=await recovered.PrepareAsync(EqAction.Recover,[],null,default);
        Assert.True(baseline.Same(await recovered.CommitAsync(rollback,true,default)));
    }

    [Fact]
    public async Task DisconnectDoesNotReplayUndoOnAnotherDesk()
    {
        var path=SpeakerPath.MainLR;
        var wire=new Wire(path);
        var probe=new DeskProbe(new(mixer,path,folder,wire),path);
        var baseline=await probe.ReadStable(default);
        var plan=await probe.Review(baseline,1,default);
        using var link=new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>probe.Trial(plan,true,_=>
        {
            link.Cancel();
            return Task.CompletedTask;
        },default,link.Token));
        Assert.False(wire.State.Same(baseline));
        Assert.Equal(3,wire.Writes.Count);
    }
}
