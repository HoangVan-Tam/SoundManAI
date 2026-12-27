using AutoEQ.Domain;
using Xunit;

namespace AutoEQ.XR18.Tests;
public class StageTests
{
    readonly ShieldRoute mic=new(1,1,0);
    readonly ToneEvidence tone=new(1,1000,-30,8,26,false,false,true);
    readonly string folder=Directory.CreateTempSubdirectory().FullName;

    [Fact]
    public void SameStageAndRouteOnly()
    {
        var s=new StageMemory(folder,"demo",1);
        Assert.Equal(new Peq(1000,-.5,6.5),s.Suggest(mic,tone));
        s.Remember(mic,1010);
        s.Remember(mic,1000);
        var reopened=new StageMemory(folder,"demo",1);
        Assert.Equal(2,reopened.Prior(mic,1000));
        Assert.Equal(-1,reopened.Suggest(mic,tone).Gain);
        Assert.Equal(0,reopened.Prior(mic,1100));
        Assert.Equal(0,reopened.Prior(new(1,1,2),1000));
        Assert.Equal(0,new StageMemory(folder,"demo",2).Prior(mic,1000));
        Assert.Equal(0,new StageMemory(folder,"192.168.1.1",1).Prior(mic,1000));
        Assert.Throws<IOException>(()=>s.Suggest(mic,tone with{Musical=true}));
        Assert.Throws<IOException>(()=>s.Suggest(mic,tone with{Rising=false}));
    }

    [Fact]
    public async Task ReadbackAndUndoBothDepths()
    {
        var s=new StageMemory(folder,"demo",1);
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        BandSource[] pair=[new(1,Instrument.Lead,-32,-15,-4),new(2,Instrument.Electric,-21,-15,5)];
        var initial=await w.Controller(pair[0]).ReadAsync(default);
        await d.ArmProtected(pair,0,[mic,new(0,18,6)],16,17,true,default,true,s);
        await d.Suppress(new Dictionary<int,double>{{1,1000},{18,2700}},default,
            [tone,tone with{Usb=18,Hz=2700,Contrast=36,Growth=12}]);
        Assert.Equal(2,s.Read().Count);
        var state=await w.Controller(pair[0]).ReadAsync(default);
        Assert.Contains(Enumerable.Range(1,4).Select(state.Band),b=>Math.Abs(b.Gain+.5)<.05 && Math.Abs(b.Q-6.5)<.1);
        await d.ResumeProtected(default);
        await d.Undo(true,_=>{},default);
        Assert.True(initial.Same(await w.Controller(pair[0]).ReadAsync(default)));
        Assert.Equal(2,s.Read().Count);
    }
}
