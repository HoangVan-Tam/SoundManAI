using System.Net;
using System.Net.Sockets;
using AutoEQ.Domain;
using Xunit;

namespace AutoEQ.XR18.Tests;

public sealed class EqTests : IDisposable
{
    private readonly string folder=Directory.CreateTempSubdirectory("autoeq-").FullName;
    private static readonly Mixer Desk=new("127.0.0.1","Bench","XR18","1.20");
    private static readonly EqSettings Settings=new(SpeakerPath.MainLR,20,20000,new());
    private static readonly Peq[] Filters=[new(500,-3,2),new(2000,-1,3)];
    private static readonly CancellationToken Token=CancellationToken.None;
    public void Dispose()=>Directory.Delete(folder,true);

    private sealed class Fixture(SpeakerPath path=SpeakerPath.MainLR):IEqWire
    {
        public EqState State=new(new EqProtocol(path).Keys.ToDictionary(k=>k,k=>k switch
        {
            "on"=>1f,"mode"=>0f,_ when EqProtocol.IsLink(k)=>0f,"1/type"=>1f,
            "1/g"=>.6f,_ when k.EndsWith("type")=>2f,_=>.5f
        }));
        public int Writes;
        public int FailAt;
        public bool Drop;
        public bool Snap;
        public Action<string>? AfterWrite;
        public Task Identify(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }
        public Task<float> Read(string key,CancellationToken token)=>Task.FromResult(State.Values[key]);
        public Task Write(string key,float value,CancellationToken token)
        {
            Writes++;
            if (Drop) return Task.CompletedTask;
            State.Values[key]=Snap && !EqProtocol.Integer(key)?MathF.Round(value*300)/300:value;
            AfterWrite?.Invoke(key);
            if (Writes==FailAt) throw new TimeoutException();
            return Task.CompletedTask;
        }
    }

    private EqController Controller(IEqWire wire,SpeakerPath path=SpeakerPath.MainLR)=>new(Desk,path,folder,wire);
    private static Task<EqReview> Prepare(EqController c,EqAction op=EqAction.Apply)=>
        c.PrepareAsync(op,Filters,Settings,Token);

    [Fact]
    public async Task FeedbackPreviewRequiresApprovalAndCanUndo()
    {
        var f=new Fixture();
        var c=Controller(f);
        var original=f.State.Copy();
        var plan=await FeedbackEq.PrepareAsync(c,1000,2,Token);
        Assert.Equal(0,f.Writes);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>c.CommitAsync(plan,false,Token));
        Assert.Equal(0,f.Writes);
        plan=await FeedbackEq.PrepareAsync(c,1000,2,Token);
        var changed=await c.CommitAsync(plan,true,Token);
        Assert.InRange(changed.Band(2).Gain,-2.001,-1.999);
        Assert.InRange(changed.Band(2).Q,7.49,7.51);
        Assert.Equal(original.Band(1),changed.Band(1));
        await Assert.ThrowsAsync<IOException>(()=>FeedbackEq.PrepareAsync(c,1020,2,Token));
        var undo=await Prepare(c,EqAction.Undo);
        Assert.True(original.Same(await c.CommitAsync(undo,true,Token)));
    }

    [Fact]
    public async Task FeedbackRefusesBypassBusAndNonPeqSlots()
    {
        var f=new Fixture();
        f.State.Values["1/g"]=.5f;
        f.State.Values["on"]=0;
        await Assert.ThrowsAsync<IOException>(()=>FeedbackEq.PrepareAsync(Controller(f),1000,2,Token));
        f.State.Values["on"]=1;
        for(int i=1;i<=6;i++) f.State.Values[$"{i}/type"]=1;
        await Assert.ThrowsAsync<IOException>(()=>FeedbackEq.PrepareAsync(Controller(f),1000,2,Token));
        var bus=new Fixture(SpeakerPath.SubBus1);
        await Assert.ThrowsAsync<IOException>(()=>FeedbackEq.PrepareAsync(Controller(bus,SpeakerPath.SubBus1),1000,2,Token));
        Assert.Equal(0,f.Writes+bus.Writes);
    }

    [Theory]
    [InlineData(119,2)]
    [InlineData(12001,1)]
    [InlineData(500,4)]
    [InlineData(500,0)]
    public void FeedbackRejectsOutOfRange(double hz,int cut)=>
        Assert.Throws<ArgumentException>(()=>FeedbackEq.Filter(hz,cut));

    [Fact]
    public async Task AutoRequiresApprovalStepsGraduallyAndRestores()
    {
        var f=new Fixture();
        var original=f.State.Copy();
        var s=await Controller(f).PreviewAutoAsync(2,Token);
        var proposal=new Peq(1000,-2,3);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>s.CutAsync(proposal,Token));
        await Assert.ThrowsAsync<InvalidOperationException>(()=>s.ArmAsync(false,Token));
        Assert.Equal(0,f.Writes);
        await s.ArmAsync(true,Token);
        Assert.Equal(-.5,(await s.CutAsync(proposal,Token)).Gain,4);
        int writes=f.Writes;
        Assert.Equal(-1,(await s.CutAsync(proposal,Token)).Gain,4);
        Assert.Equal(writes+1,f.Writes);
        Assert.Equal(original.Band(1),f.State.Band(1));
        await Assert.ThrowsAsync<InvalidOperationException>(()=>s.CutAsync(proposal,Token));
        await Assert.ThrowsAsync<InvalidOperationException>(()=>s.RestoreAsync(false,Token));
        await s.RestoreAsync(true,Token);
        Assert.True(original.Same(f.State));
    }

    [Fact]
    public async Task AutoProtectsEarlierChangesOnSessionRestore()
    {
        var f=new Fixture();
        var c=Controller(f);
        var prior=await c.CommitAsync(await Prepare(c),true,Token);
        var s=await c.PreviewAutoAsync(1,Token);
        await s.ArmAsync(true,Token);
        await s.CutAsync(new(4000,-1,2),Token);
        await s.RestoreAsync(true,Token);
        Assert.True(prior.Same(f.State));
    }

    [Fact]
    public async Task AutoRefusesBypassNonPeqAndSub()
    {
        var f=new Fixture();
        f.State.Values["on"]=0;
        await Assert.ThrowsAsync<IOException>(()=>Controller(f).PreviewAutoAsync(6,Token));
        f.State.Values["on"]=1;
        for(int i=2;i<=6;i++) f.State.Values[$"{i}/type"]=1;
        await Assert.ThrowsAsync<IOException>(()=>Controller(f).PreviewAutoAsync(6,Token));
        await Assert.ThrowsAsync<ArgumentException>(()=>Controller(f,SpeakerPath.SubBus1).PreviewAutoAsync(1,Token));
        Assert.Equal(0,f.Writes);
    }

    [Fact]
    public async Task AutoBlocksForeignEditsAndExpiredAuthorization()
    {
        var f=new Fixture();
        var session=await Controller(f).PreviewAutoAsync(2,Token);
        await session.ArmAsync(true,Token);
        f.State.Values["6/g"]=.6f;
        await Assert.ThrowsAsync<IOException>(()=>session.CutAsync(new(1000,-1,2),Token));
        f.State.Values["6/g"]=.5f;
        await Assert.ThrowsAsync<InvalidOperationException>(()=>session.CutAsync(new(1000,-1,2),Token));
        Assert.Equal(0,f.Writes);
    }

    [Fact]
    public async Task AutoLimitsPerBandAndDistinctSlots()
    {
        var f=new Fixture();
        var c=Controller(f);
        var s=await c.PreviewAutoAsync(6,Token);
        await s.ArmAsync(true,Token);
        for(int i=0;i<4;i++) await s.CutAsync(new(250,-2,3),Token);
        await Assert.ThrowsAsync<IOException>(()=>s.CutAsync(new(250,-2,3),Token));
        Assert.Equal(-2,s.Cuts.Single().Gain,4);
        await s.RestoreAsync(true,Token);
        s=await c.PreviewAutoAsync(6,Token);
        await s.ArmAsync(true,Token);
        foreach(int hz in new[]{250,500,1000}) await s.CutAsync(new(hz,-1,3),Token);
        await Assert.ThrowsAsync<IOException>(()=>s.CutAsync(new(2000,-1,3),Token));
        Assert.Equal(3,s.Cuts.Length);
    }

    [Fact]
    public async Task AutoPartialFailureLocksAndSupportsRecovery()
    {
        var f=new Fixture{FailAt=2};
        var original=f.State.Copy();
        var c=Controller(f);
        var session=await c.PreviewAutoAsync(6,Token);
        await session.ArmAsync(true,Token);
        await Assert.ThrowsAsync<TimeoutException>(()=>session.CutAsync(new(1000,-1,3),Token));
        await Assert.ThrowsAsync<IOException>(()=>c.PreviewAutoAsync(6,Token));
        var recovery=await Prepare(c,EqAction.Recover);
        Assert.True(original.Same(await c.CommitAsync(recovery,true,Token)));
    }

    [Theory]
    [InlineData(1000,1,2)]
    [InlineData(100,-1,2)]
    [InlineData(8001,-1,2)]
    [InlineData(1000,-1,7)]
    public async Task AutoRejectsOutOfPolicy(double hz,double gain,double q)
    {
        var f=new Fixture();
        var s=await Controller(f).PreviewAutoAsync(2,Token);
        await s.ArmAsync(true,Token);
        await Assert.ThrowsAsync<ArgumentException>(()=>s.CutAsync(new(hz,gain,q),Token));
        Assert.Equal(0,f.Writes);
    }

    [Fact]
    public void PathsTypesAndScaling()
    {
        var lr=new EqProtocol(SpeakerPath.MainLR);
        var bus=new EqProtocol(SpeakerPath.SubBus1);
        Assert.Equal(26,lr.Keys.Count);
        Assert.Equal(27,bus.Keys.Count);
        Assert.Equal("/bus/1/eq/6/type",bus.Address("6/type"));
        Assert.Equal("/lr/eq/1/f",lr.Address("1/f"));
        Assert.Equal("/config/buslink/1-2",bus.Address(EqProtocol.Link));
        Assert.IsType<int>(lr.Set("on",1).Values[0]);
        Assert.IsType<int>(lr.Set("2/type",2).Values[0]);
        Assert.IsType<float>(lr.Set("2/q",.5f).Values[0]);
        Assert.Equal(1f/3,EqProtocol.Encode(200,"f"),6);
        Assert.Equal(.4f,EqProtocol.Encode(-3,"g"),6);
        Assert.Equal(.5f,EqProtocol.Encode(Math.Sqrt(3),"q"),6);
        Assert.Equal(0,EqProtocol.Encode(10,"q"));
        Assert.Equal(1,EqProtocol.Encode(.3,"q"));
        Assert.Throws<ArgumentException>(()=>lr.Address("7/g"));
        Assert.Throws<InvalidOperationException>(()=>lr.Set("mode",0));
        Assert.Throws<InvalidOperationException>(()=>bus.Set(EqProtocol.Link,0));
        Assert.Throws<InvalidDataException>(()=>lr.Set("1/g",float.NaN));
    }

    [Fact]
    public async Task ApprovalAndFreshnessRequired()
    {
        var f=new Fixture();
        var c=Controller(f);
        var plan=await Prepare(c);
        await Assert.ThrowsAsync<InvalidOperationException>(()=>c.CommitAsync(plan,false,Token));
        plan=await Prepare(c);
        plan.Target.Values["2/g"]=1;
        await Assert.ThrowsAsync<InvalidOperationException>(()=>c.CommitAsync(plan,true,Token));
        plan=await Prepare(c);
        f.State.Values["5/q"]=.2f;
        await Assert.ThrowsAsync<IOException>(()=>c.CommitAsync(plan,true,Token));
        Assert.Equal(0,f.Writes);
    }

    [Fact]
    public async Task PersistReadbackUndoAndRestore()
    {
        var f=new Fixture { Snap=true };
        var c=Controller(f);
        var original=await c.SnapshotAsync(Token);
        var first=await c.CommitAsync(await Prepare(c),true,Token);
        Assert.Equal(.6f,first.Values["1/g"]);
        Assert.True(first.Same(f.State));
        Assert.True(File.Exists(c.SnapshotFile));
        c=Controller(f);
        var second=await c.PrepareAsync(EqAction.Apply,[new(4500,-1,1)],Settings,Token);
        await c.CommitAsync(second,true,Token);
        var undo=await c.CommitAsync(await Prepare(c,EqAction.Undo),true,Token);
        Assert.True(first.Same(undo));
        var restored=await c.CommitAsync(await Prepare(c,EqAction.Restore),true,Token);
        Assert.True(original.Same(restored));
        Assert.False(c.RecoveryNeeded);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(6)]
    public async Task LostReplyAfterMutationRecoversAcrossRestart(int failed)
    {
        var f=new Fixture {FailAt=failed};
        var c=Controller(f);
        var original=f.State.Copy();
        var plan=await Prepare(c);
        await Assert.ThrowsAsync<TimeoutException>(()=>c.CommitAsync(plan,true,Token));
        Assert.True(c.RecoveryNeeded);
        Assert.Equal(failed,f.Writes);
        var fresh=Controller(f);
        await Assert.ThrowsAsync<IOException>(()=>Prepare(fresh));
        var recovery=await Prepare(fresh,EqAction.Recover);
        Assert.Equal(failed,f.Writes);
        Assert.True(original.Same(await fresh.CommitAsync(recovery,true,Token)));
        Assert.False(fresh.RecoveryNeeded);
    }

    [Fact]
    public async Task MissingWriteAndExternalEditDoNotTriggerBlindRollback()
    {
        var f=new Fixture {Drop=true};
        var c=Controller(f);
        var plan=await Prepare(c);
        await Assert.ThrowsAsync<IOException>(()=>c.CommitAsync(plan,true,Token));
        f.State.Values["6/g"]=.2f;
        await Assert.ThrowsAsync<IOException>(()=>Prepare(c,EqAction.Recover));
        Assert.Equal(1,f.Writes);
    }

    [Fact]
    public async Task RejectIncompatibleModesLinkedBusAndUnsafeFilters()
    {
        var f=new Fixture();
        var c=Controller(f);
        f.State.Values["mode"]=1;
        await Assert.ThrowsAsync<IOException>(()=>Prepare(c));
        f.State.Values["mode"]=0;
        f.State.Values["on"]=0;
        await Assert.ThrowsAsync<IOException>(()=>Prepare(c));
        f.State.Values["on"]=1;
        await Assert.ThrowsAsync<IOException>(()=>c.PrepareAsync(EqAction.Apply,[new(100,-7,1)],Settings,Token));
        await Assert.ThrowsAsync<IOException>(()=>c.PrepareAsync(EqAction.Apply,[new(100,-5,1),new(105,-5,2)],Settings,Token));
        var b=new Fixture(SpeakerPath.SubBus1);
        b.State.Values[EqProtocol.Link]=1;
        await Assert.ThrowsAsync<IOException>(()=>Prepare(Controller(b,SpeakerPath.SubBus1)));
        Assert.Equal(0,f.Writes+b.Writes);
    }

    [Fact]
    public async Task StopDuringWriteRequiresRecovery()
    {
        using var cancel=new CancellationTokenSource();
        var f=new Fixture { AfterWrite=_=>cancel.Cancel() };
        var c=Controller(f);
        var original=f.State.Copy();
        var review=await Prepare(c);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>c.CommitAsync(review,true,cancel.Token));
        Assert.Equal(1,f.Writes);
        f.AfterWrite=null;
        var restart=Controller(f);
        Assert.True(original.Same(await restart.CommitAsync(await Prepare(restart,EqAction.Recover),true,Token)));
    }

    [Fact]
    public async Task WrongIdentityCannotReuseSavedState()
    {
        var f=new Fixture();
        await Controller(f).SnapshotAsync(Token);
        var wrong=new EqController(Desk with {Firmware="1.21"},SpeakerPath.MainLR,folder,f);
        await Assert.ThrowsAsync<IOException>(()=>Prepare(wrong));
        Assert.Equal(0,f.Writes);
    }

    [Fact]
    public async Task RoundingOutsideQBudgetStopsBeforeGain()
    {
        var f=new Fixture();
        var original=f.State.Copy();
        f.AfterWrite=key=> { if(key=="2/q") f.State.Values[key]+=.005f; };
        var c=Controller(f);
        var plan=await c.PrepareAsync(EqAction.Apply,[new(500,-3,.5)],Settings,Token);
        await Assert.ThrowsAsync<IOException>(()=>c.CommitAsync(plan,true,Token));
        Assert.True(f.State.Flat(2));
        f.AfterWrite=null;
        Assert.True(original.Same(await c.CommitAsync(await Prepare(c,EqAction.Recover),true,Token)));
    }

    [Fact]
    public async Task ActualUdpBusApplyAndRestore()
    {
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var token=timeout.Token;
        using var peer=new UdpClient(new IPEndPoint(IPAddress.Loopback,0));
        var path=SpeakerPath.SubBus1;
        var protocol=new EqProtocol(path);
        int port=((IPEndPoint)peer.Client.LocalEndPoint!).Port;
        using var safety=new SessionSafety(port,token);
        safety.Heartbeat(Desk);
        var wire=new EqWire(Desk,protocol,port);
        var desk=Controller(wire,path);
        var f=new Fixture(path);
        f.State.Values["1/g"]=.5f;
        f.State.Values["on"]=0;
        var before=f.State.Copy();
        var server=Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                var packet=await peer.ReceiveAsync(token);
                var msg=Osc.Decode(packet.Buffer);
                object[] reply;
                if (msg.Path=="/xinfo") reply=[Desk.Address,Desk.Name,Desk.Model,Desk.Firmware];
                else
                {
                    string key=protocol.Keys.Single(k=>protocol.Address(k)==msg.Path);
                    if (msg.Values.Length>0)
                    {
                        Assert.StartsWith("/bus/1/eq/",msg.Path);
                        f.State.Values[key]=Convert.ToSingle(msg.Values[0]);
                        continue; // No write acknowledgement
                    }
                    reply=EqProtocol.Integer(key)?[(int)f.State.Values[key]]:[f.State.Values[key]];
                }
                await peer.SendAsync(new Osc(msg.Path,reply).Encode(),packet.RemoteEndPoint,token);
            }
        });
        try
        {
            var plan=await desk.PrepareAsync(EqAction.Apply,[new(60,-3,1)],Settings with {Path=path},token);
            var after=await desk.CommitAsync(plan,true,token);
            Assert.Equal(1,after.Values["on"]);
            Assert.Equal(-3,after.Band(2).Gain,4);
            var restore=await desk.PrepareAsync(EqAction.Restore,[],null,token);
            Assert.True(before.Same(await desk.CommitAsync(restore,true,token)));
        }
        finally
        {
            timeout.Cancel();
            try {await server;} catch(OperationCanceledException) { }
        }
    }

    [Fact]
    public async Task AntiTwoDistinctNotchesAndRecall()
    {
        var f=new Fixture();
        var start=f.State.Copy();
        var c=Controller(f);
        await Assert.ThrowsAsync<ArgumentException>(()=>c.PreviewAutoAsync(3,Token,true));
        var s=await c.PreviewAutoAsync(2,Token,true);
        await s.ArmAsync(true,Token);
        foreach(int hz in new[]{1000,2500})
        {
            var band=await s.CutAsync(FeedbackEq.Filter(hz,1),Token);
            Assert.Equal(-1,band.Gain,4);
            Assert.Equal(7.5,band.Q,4);
        }
        await Assert.ThrowsAsync<InvalidOperationException>(()=>s.CutAsync(FeedbackEq.Filter(5000,1),Token));
        await s.RestoreAsync(true,Token);
        Assert.True(start.Same(f.State));
    }

    [Theory]
    [InlineData(1020,-1,7.5)]
    [InlineData(2500,-2,7.5)]
    [InlineData(2500,-1,3)]
    public async Task AntiRejectsNearOrUnsafeCuts(double hz,double gain,double q)
    {
        var f=new Fixture();
        var s=await Controller(f).PreviewAutoAsync(2,Token,true);
        await s.ArmAsync(true,Token);
        await s.CutAsync(FeedbackEq.Filter(1000,1),Token);
        var before=f.State.Copy();
        var ex=await Record.ExceptionAsync(()=>s.CutAsync(new Peq(hz,gain,q),Token));
        Assert.True(ex is IOException or ArgumentException);
        Assert.True(before.Same(f.State));
    }

    public static IEnumerable<object[]> IndividualPaths()
    {
        for(int i=1;i<=16;i++) yield return [Enum.Parse<SpeakerPath>("Mic"+i),i,true];
        for(int i=1;i<=6;i++) yield return [i==1?SpeakerPath.SubBus1:Enum.Parse<SpeakerPath>("Bus"+i),i,false];
    }

    [Theory]
    [MemberData(nameof(IndividualPaths))]
    public async Task AntiOnlyWritesSelectedUnlinkedPath(SpeakerPath path,int n,bool channel)
    {
        var protocol=new EqProtocol(path);
        var root=channel?$"/ch/{n:00}/eq/":$"/bus/{n}/eq/";
        int pair=((n+1)/2)*2;
        string link=$"/config/{(channel?"ch":"bus")}link/{pair-1}-{pair}";
        Assert.Equal(link,protocol.Address(link));
        Assert.Throws<InvalidOperationException>(()=>protocol.Set(link,1));
        Assert.Equal(channel?18:27,protocol.Keys.Count);
        Assert.Equal(!channel,protocol.Keys.Contains("mode"));
        Assert.All(protocol.Keys.Where(k=>k!=link),k=>Assert.Equal(root+k,protocol.Address(k)));
        if(channel) Assert.Throws<ArgumentException>(()=>protocol.Address("5/g"));
        var f=new Fixture(path);
        var c=Controller(f,path);
        f.State.Values[link]=1;
        await Assert.ThrowsAsync<IOException>(()=>c.PreviewAutoAsync(1,Token,true));
        Assert.Equal(0,f.Writes);
        f.State.Values[link]=0;
        var before=f.State.Copy();
        f.AfterWrite=k=>Assert.Contains(k,new[]{"2/g","2/q","2/f"});
        var session=await c.PreviewAutoAsync(1,Token,true);
        await session.ArmAsync(true,Token);
        await session.CutAsync(FeedbackEq.Filter(1000,1),Token);
        Assert.Equal(-1,f.State.Band(2).Gain,4);
        await session.RestoreAsync(true,Token);
        Assert.True(before.Same(f.State));
    }

    [Fact]
    public async Task AntiRecoveryIsScopedAndRechecksStereoLink()
    {
        var mic=new Fixture(SpeakerPath.Mic16){FailAt=2};
        var bus=new Fixture(SpeakerPath.Bus6);
        var c=Controller(mic,SpeakerPath.Mic16);
        var b=Controller(bus,SpeakerPath.Bus6);
        var initial=mic.State.Copy();
        var m=await c.PreviewAutoAsync(1,Token,true);
        await m.ArmAsync(true,Token);
        await Assert.ThrowsAsync<TimeoutException>(()=>m.CutAsync(FeedbackEq.Filter(2000,1),Token));
        Assert.NotEqual(c.SnapshotFile,b.SnapshotFile);
        var s=await b.PreviewAutoAsync(1,Token,true);
        await s.ArmAsync(true,Token);
        bus.State.Values["/config/buslink/5-6"]=1;
        await Assert.ThrowsAsync<IOException>(()=>s.CutAsync(FeedbackEq.Filter(1000,1),Token));
        Assert.Equal(0,bus.Writes);
        await c.CommitAsync(await Prepare(c,EqAction.Recover),true,Token);
        Assert.True(initial.Same(mic.State));
    }

    [Fact]
    public async Task MultiIndependentMicAndBusCanRecallVerifiedChanges()
    {
        var mic=new Fixture(SpeakerPath.Mic1);
        var bus=new Fixture(SpeakerPath.Bus2);
        var a=mic.State.Copy();var b=bus.State.Copy();
        var group=await GroupFeedback.Preview([new(1,16,0),new(8,11,2)],
            p=>Controller(p==SpeakerPath.Bus2?bus:mic,p),Token);
        var hits=new Dictionary<int,double>{{1,1000},{8,2500}};
        await Assert.ThrowsAsync<InvalidOperationException>(()=>group.Apply(hits,_=>{},Token));
        await group.Arm(true,Token);
        await group.Apply(hits,_=>{},Token);
        Assert.True(group.Complete);
        Assert.Equal(1000,mic.State.Band(2).Hz,2);
        Assert.Equal(2500,bus.State.Band(2).Hz,2);
        await group.Restore(true,_=>{},Token);
        Assert.True(mic.State.Same(a) && bus.State.Same(b));
    }

    [Fact]
    public async Task MultiProtectsSharedBusAndRejectsWrongController()
    {
        MicRoute[] routes=[new(1,1,3),new(2,2,3)];
        var bus=new Fixture(SpeakerPath.Bus3);
        await Assert.ThrowsAsync<IOException>(()=>GroupFeedback.Preview(routes,p=>Controller(bus),Token));
        var group=await GroupFeedback.Preview(routes,p=>Controller(bus,p),Token);
        await group.Arm(true,Token);
        await group.Apply(new Dictionary<int,double>{{1,1000},{2,2500}},_=>{},Token);
        Assert.Equal(0,bus.Writes);
        await group.Apply(new Dictionary<int,double>{{2,2500}},_=>{},Token);
        Assert.Single(group.Changed);
    }

    [Fact]
    public async Task MultiFailedWriteKeepsSuccessfulDestinationRecoverable()
    {
        var mic=new Fixture(SpeakerPath.Mic16);
        var bus=new Fixture(SpeakerPath.Bus6){FailAt=2};
        var a=mic.State.Copy();var b=bus.State.Copy();
        var c=Controller(bus,SpeakerPath.Bus6);
        var group=await GroupFeedback.Preview([new(16,16,0),new(1,1,6)],p=>p==SpeakerPath.Bus6?c:Controller(mic,p),Token);
        await group.Arm(true,Token);
        await Assert.ThrowsAsync<TimeoutException>(()=>group.Apply(new Dictionary<int,double>{{16,800},{1,3000}},_=>{},Token));
        Assert.Single(group.Changed);
        await group.Restore(true,_=>{},Token);
        Assert.True(mic.State.Same(a));
        await c.CommitAsync(await Prepare(c,EqAction.Recover),true,Token);
        Assert.True(bus.State.Same(b));
    }

    [Fact]
    public void MultiRejectsDuplicateSources()
    {
        Assert.Throws<ArgumentException>(()=>MicRoute.Validate([new(1,2,0),new(2,2,1)]));
        Assert.Throws<ArgumentException>(()=>MicRoute.Validate([new(2,2,0),new(2,1,1)]));
        Assert.Throws<ArgumentException>(()=>MicRoute.Validate([new(1,2,7),new(2,1,1)]));
    }

    private sealed class PausedWire(Fixture inner):IEqWire
    {
        public TaskCompletionSource Resume=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task Identify(CancellationToken token)=>inner.Identify(token);
        public Task<float> Read(string key,CancellationToken token)=>inner.Read(key,token);
        public async Task Write(string key,float value,CancellationToken token)
        {
            await Resume.Task.WaitAsync(token);
            await inner.Write(key,value,token);
        }
    }

    [Fact]
    public async Task MultiCanProcessBusWhileMicConfirmationIsOutstanding()
    {
        var mic=new PausedWire(new Fixture(SpeakerPath.Mic1));
        var bus=new Fixture(SpeakerPath.Bus4);
        var group=await GroupFeedback.Preview([new(1,1,0),new(2,2,4)],
            p=>Controller(p==SpeakerPath.Bus4?bus:mic,p),Token);
        await group.Arm(true,Token);
        var first=group.Apply(new Dictionary<int,double>{{1,1000}},_=>{},Token);
        Assert.False(first.IsCompleted);
        await group.Apply(new Dictionary<int,double>{{2,2200}},_=>{},Token);
        Assert.True(group.Used(SpeakerPath.Bus4));
        Assert.False(group.Used(SpeakerPath.Mic1));
        mic.Resume.SetResult();
        await first;
        Assert.True(group.Complete);
    }
}
