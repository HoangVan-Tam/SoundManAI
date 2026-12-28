using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;

public class BandTests
{
    private static readonly CancellationToken T=CancellationToken.None;
    private static readonly BandSource lead=new(1,Instrument.Lead,-25,-12,7);
    private static readonly BandSource bass=new(16,Instrument.Bass,-15,-7,4);
    private static readonly BandSource keys=new(17,Instrument.Keys,-25,-12,4);
    private static void NoLog(string s){}
    [Theory]
    [InlineData(.0625,-60)]
    [InlineData(.25,-30)]
    [InlineData(.5,-10)]
    [InlineData(.75,0)]
    [InlineData(1,10)]
    public void FaderBreakpoints(double raw,double db)
    {
        Assert.Equal(db,BandLevels.Db((float)raw),5);
        Assert.Equal((float)raw,BandLevels.Raw(db));
    }

    [Fact]
    public async Task AppliesAndRecallsAllInputs()
    {
        var wire=new MockStrip();
        using var run=new BandDesk(null,"",wire);
        var sources=Enumerable.Range(1,17).Select(i=>i==1?lead:i==17?keys:bass with{Channel=i}).ToArray();
        await run.Prepare(sources,1,true,true,T);
        Assert.Equal(17,run.Preview.Length);
        await Assert.ThrowsAsync<IOException>(()=>run.Apply(false,NoLog,T));
        Assert.Empty(wire.Values);
        await run.Apply(true,NoLog,T);
        Assert.Equal(-12,BandLevels.Db(wire.Values["/ch/16/mix/fader"]),3);
        Assert.True(wire.Values["/ch/01/mix/07/level"]>0);
        Assert.True(wire.Values["/rtn/aux/mix/07/level"]>0);
        Assert.False(wire.Values.ContainsKey("/ch/16/mix/07/level"));
        Assert.All(wire.Values.Keys,k=>Assert.DoesNotContain("/lr/",k));
        Assert.Equal(-2,(await wire.Controller(lead).ReadAsync(T)).Band(1).Gain,3);
        await run.Undo(true,NoLog,T);
        Assert.Equal(.5f,wire.Values["/ch/16/mix/fader"]);
        Assert.Equal(0,wire.Values["/ch/01/mix/07/level"]);
        Assert.True((await wire.Controller(keys).ReadAsync(T)).Flat(1));
    }
    [Fact]
    public async Task RecoveryDetectsFirstChannelConflictBeforeRestoringLastChannel()
    {
        var wire=new MockStrip();
        using var run=new BandDesk(null,"",wire);
        await run.Prepare([lead,bass],1,false,true,T);
        await run.Apply(true,NoLog,T);
        wire.Values["/ch/01/mix/07/level"]=.7f;
        var last=wire.Values["/ch/16/mix/fader"];
        Assert.NotEqual(.5f,last);
        await Assert.ThrowsAsync<IOException>(()=>run.Undo(true,NoLog,T));
        Assert.Equal(last,wire.Values["/ch/16/mix/fader"]);
        Assert.Equal(.7f,wire.Values["/ch/01/mix/07/level"]);
        Assert.True(run.Pending);
    }

    [Fact]
    public async Task RejectsStereoOrWrongFxOrMute()
    {
        var w=new MockStrip();using var run=new BandDesk(null,"",w);
        foreach(var key in new[]{"/config/chlink/1-2","/fx/2/insert","/ch/01/mix/08/tap","/ch/01/mix/on"})
        {
            w.Values.Clear();w.Values[key]=key.EndsWith("/on")?0:1;
            await Assert.ThrowsAsync<IOException>(()=>run.Prepare([lead],2,true,true,T));
            Assert.False(run.Ready);
        }
    }
    [Fact]
    public async Task ProtectsForeignFadersAndPresetChanges()
    {
        var w=new MockStrip();using var run=new BandDesk(null,"",w);
        await run.Prepare([lead],1,true,true,T);
        w.Values["/fx/1/type"]=12;
        await Assert.ThrowsAsync<IOException>(()=>run.Apply(true,NoLog,T));
        Assert.False(run.Pending);
        await run.Prepare([lead,bass],0,false,true,T);
        w.Values["/ch/16/mix/fader"]=.2f;
        await Assert.ThrowsAsync<IOException>(()=>run.Apply(true,NoLog,T));
        Assert.False(run.Pending);
    }
    [Fact]
    public async Task PersistentRecallSurvivesInterruptionAndBlocksStaleWriter()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var mixer=new Mixer("127.0.0.1","Mẫu","XR18","Test");
            var wire=new MockStrip();
            using var run=new BandDesk(mixer,dir.FullName,wire);
            using var stale=new BandDesk(mixer,dir.FullName,wire);
            await run.Prepare([lead,bass],1,false,true,T);
            await stale.Prepare([lead],1,false,false,T);
            using var stop=new CancellationTokenSource();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>run.Apply(true,_=>stop.Cancel(),stop.Token));
            await Assert.ThrowsAsync<IOException>(()=>stale.Apply(true,NoLog,T));
            using var recovery=new BandDesk(mixer,dir.FullName,wire);
            Assert.True(recovery.Pending);
            await recovery.Undo(true,NoLog,T);
            Assert.Equal(0,wire.Values["/ch/01/mix/07/level"]);
        }
        finally{dir.Delete(true);}
    }
    [Fact]
    public void NeverRaisesHotSourcesAndLimitsMoves()
    {
        Assert.Equal(.5f,BandLevels.Balance(bass,.5f,0));
        Assert.Equal(-8,BandLevels.Db(BandLevels.Balance(lead,.5f,0)),3);
        Assert.Equal(0,BandLevels.Reverb(bass,.5f));
        Assert.True(BandLevels.Db(BandLevels.Reverb(lead,0))<=-20.999);
    }
}
