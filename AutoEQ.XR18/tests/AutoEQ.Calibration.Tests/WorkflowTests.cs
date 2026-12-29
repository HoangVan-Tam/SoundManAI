using AutoEQ.Application;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Xunit;

namespace AutoEQ.Calibration.Tests;

public sealed class WorkflowTests:IDisposable
{
    private sealed class Wire(SpeakerPath path):IEqWire
    {
        public EqState State=new(new EqProtocol(path).Keys.ToDictionary(k=>k,k=>k switch
        {
            "mode" or EqProtocol.Link=>0f,"on"=>1f,_ when k.EndsWith("/type")=>2f,_=>.5f
        }));
        public bool Fail;
        public int Writes;
        public Task Identify(CancellationToken token) {token.ThrowIfCancellationRequested();return Task.CompletedTask;}
        public Task<float> Read(string key,CancellationToken token)=>Task.FromResult(State.Values[key]);
        public Task Write(string key,float value,CancellationToken token)
        {
            State.Values[key]=value;
            Writes++;
            if (Fail) throw new IOException("Lost after write.");
            return Task.CompletedTask;
        }
    }

    private sealed class Bench:IMeasurementCapture,IAudioCapture
    {
        public List<SpeakerPath> Calls=[];
        public UsbDevice Connected=new(9,"usb","XR18",48000,18,18);
        public UsbDevice[] Discover()=>[Connected];
        public Task MonitorAsync(UsbDevice device,int channel,ISpectrumAnalyzer analyzer,IProgress<MeterReading> progress,
            CancellationToken token)=>throw new NotSupportedException();
        public CancellationTokenSource? Cancel;
        public Task<CapturePair> MeasureAsync(UsbDevice device,Routing route,float[] stimulus,
            IProgress<int> progress,CancellationToken token)
        {
            Assert.Equal(Connected,device);
            Calls.Add(route.Path);
            if (Calls.Count==2) Cancel?.Cancel();
            token.ThrowIfCancellationRequested();
            var mic=new float[stimulus.Length];
            double low=0;
            for(int i=0;i<mic.Length;i++)
            {
                double x=stimulus[i];
                low+=.013*(x-low);
                double main=x-low, sub=low;
                mic[i]=(float)(route.Path switch
                {
                    SpeakerPath.MainLR=>main,SpeakerPath.SubBus1=>sub,_=>main+sub
                });
            }
            return Task.FromResult(new CapturePair(stimulus,mic));
        }
    }

    private readonly string dir=Directory.CreateTempSubdirectory("ae8-").FullName;
    private readonly Mixer mixer=new("127.0.0.1","Test","XR18","1.20");
    private readonly Wire[] wires=[new(SpeakerPath.MainLR),new(SpeakerPath.SubBus1)];
    private readonly Bench audio=new();
    private readonly Setup setup=new(new(1,"usb","XR18",48000,18,18),1,2,18,16,17,-54,[],100,
        new(SpeakerPath.MainLR,100,12000,new(-.8),1),new(SpeakerPath.SubBus1,30,130,new(3),1));
    private readonly IProgress<string> progress=new Progress<string>();
    private readonly CancellationToken token=CancellationToken.None;
    private ProfileStore Store=>new(dir);
    private EqController Desk(Mixer m,SpeakerPath path)=>new(m,path,dir,wires[(int)path]);
    private CalibrationWorkflow Flow=>new(Store,audio,Desk);
    public void Dispose()=>Directory.Delete(dir,true);

    [Fact]
    public async Task SqliteRoundTripRejectsStaleAndFinalUpdates()
    {
        var p=await Flow.Begin("Room 'A'",mixer,setup,token);
        var stale=Store.Load(p.Id);
        Assert.Single(Store.List());
        Assert.Equal(p.Name,stale.Name);
        p.Note="committed";
        Store.Save(p);
        Assert.Throws<IOException>(()=>Store.Save(stale));
        Assert.Equal("committed",Store.Load(p.Id).Note);
        p.Complete=true;
        Store.Save(p);
        Assert.Throws<IOException>(()=>Store.Save(p));
    }

    [Fact]
    public async Task FullWorkflowResumeInterruptedWriteAndRecall()
    {
        var p=await Flow.Begin("Bench",mixer,setup,token);
        var flow=Flow;
        await Assert.ThrowsAsync<InvalidOperationException>(()=>flow.Sequence(p,false,progress,token));
        Assert.Empty(audio.Calls);
        using var stop=new CancellationTokenSource();
        audio.Cancel=stop;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>flow.Sequence(p,true,progress,stop.Token));
        p=Store.Load(p.Id);
        Assert.Single(p.Before);
        audio.Connected=audio.Connected with {Id=25};
        await flow.Sequence(p,true,progress,token);
        Assert.Equal(3,p.Before.Count);
        Assert.All(p.Proposals,q=>Assert.Single(q.Filters));
        var review=await flow.Prepare(p,Operation.Apply,token);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>flow.Commit(p,review,false,progress,token));
        Assert.All(wires,w=>Assert.Equal(0,w.Writes));
        wires[1].Fail=true;
        var approved=await flow.Prepare(p,Operation.Apply,token);
        await Assert.ThrowsAsync<IOException>(()=>flow.Commit(p,approved,true,progress,token));
        p=Store.Load(p.Id);
        Assert.Single(p.Applied);
        int mainWrites=wires[0].Writes;
        wires[1].Fail=false;
        flow=Flow;
        await Assert.ThrowsAsync<IOException>(()=>flow.Prepare(p,Operation.Apply,token));
        var sub=Desk(mixer,SpeakerPath.SubBus1);
        var recovery=await sub.PrepareAsync(EqAction.Recover,[],null,token);
        await sub.CommitAsync(recovery,true,token);
        var remaining=await flow.Prepare(p,Operation.Apply,token);
        Assert.Single(remaining.Plans);
        await flow.Commit(p,remaining,true,progress,token);
        Assert.Equal(mainWrites,wires[0].Writes);
        await flow.Sequence(p,true,progress,token);
        var saved=Store.Load(p.Id);
        Assert.True(saved.Complete);
        string restored=Path.Combine(dir,"restored");
        var imported=new ProfileStore(restored);
        Assert.True(imported.Merge(restored,Store.Snapshot(dir,dir)).Added>=1);
        Assert.Equal(saved.Name,imported.Load(saved.Id).Name);
        Assert.Equal(3,saved.After.Count);
        Assert.Equal(new[]{SpeakerPath.MainLR,SpeakerPath.SubBus1,SpeakerPath.SubBus1,SpeakerPath.Combined,
            SpeakerPath.MainLR,SpeakerPath.SubBus1,SpeakerPath.Combined},audio.Calls);
        // The test mic does not respond to EQ. Verification must report no improvement.
        var v=Verification.Compare(saved,0);
        Assert.Equal(v.Before,v.After,8);
        var restore=await flow.Prepare(saved,Operation.Original,token);
        await flow.Commit(saved,restore,true,progress,token);
        for(int i=0;i<2;i++) Assert.True(wires[i].State.Same(saved.Original[i]));
        var recall=await flow.Prepare(saved,Operation.Recall,token);
        await flow.Commit(saved,recall,true,progress,token);
        for(int i=0;i<2;i++) Assert.True(wires[i].State.Same(saved.Applied[i]));
    }

    [Fact]
    public async Task DriftOrMissingDryFeedPreventsPlayback()
    {
        await Assert.ThrowsAsync<ArgumentException>(()=>Flow.Begin("Bad",mixer,setup with {Dry=0},token));
        var p=await Flow.Begin("Test",mixer,setup,token);
        wires[1].State.Values["4/g"]=.55f;
        await Assert.ThrowsAsync<IOException>(()=>Flow.Sequence(p,true,progress,token));
        Assert.Empty(audio.Calls);
    }

    [Fact]
    public async Task ChangedUidBlocksResumeWithoutPlayback()
    {
        var p=await Flow.Begin("Reconnect",mixer,setup,token);
        audio.Connected=audio.Connected with {Uid="other"};
        await Assert.ThrowsAsync<IOException>(()=>Flow.Sequence(Store.Load(p.Id),true,progress,token));
        Assert.Empty(audio.Calls);
    }

    [Fact]
    public async Task ScoresMeasuredChangesAndRejectsSparseCoverage()
    {
        var p=await Flow.Begin("Scores",mixer,setup,token);
        var points=Enumerable.Range(0,10).Select(i=>new Comparison(101*Math.Pow(2,i/24.0),4,0,0,false)).ToArray();
        p.Proposals=[new([],[],points,4,0,0,"Test")];
        AlignmentCapture Trace(double level,int n)=>new(setup.Device,setup.Route(SpeakerPath.MainLR),
            -54,[],-60,new(points.Select((x,i)=>new ResponseBin(x.Hz,level,0,.99,35,i<n)).ToArray(),44,-80));
        p.Before.Add(Trace(4,10));
        p.After.Add(Trace(-1,9));
        var result=Verification.Compare(p,0);
        Assert.Equal(4,result.Before,6);
        Assert.Equal(1,result.After,6);
        Assert.Equal(9,result.Cells);
        p.After[0]=Trace(6,10);
        Assert.Equal(6,Verification.Compare(p,0).After,6);
        p.After[0]=Trace(0,6);
        Assert.Throws<InvalidDataException>(()=>Verification.Compare(p,0));
    }

    [Fact]
    public async Task RecallCannotChangeUnownedFilterOrWrongMixer()
    {
        wires[0].State.Values["1/g"]=.61f;
        var p=await Flow.Begin("Safe",mixer,setup,token);
        var desk=Desk(mixer,SpeakerPath.MainLR);
        var invalid=p.Original[0].Copy();
        invalid.Values["1/g"]=.5f;
        await Assert.ThrowsAsync<IOException>(()=>desk.PrepareRecallAsync(mixer,p.Original[0],invalid,token));
        await Assert.ThrowsAsync<IOException>(()=>desk.PrepareRecallAsync(mixer with {Name="Other"},p.Original[0],invalid,token));
        Assert.Equal(0,wires[0].Writes);
    }
}
