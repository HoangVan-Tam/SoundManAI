using Xunit;
using AutoEQ.Domain;

namespace AutoEQ.XR18.Tests;

public class AdjustmentHistoryTests
{
    readonly BandChange edit=new(new(1,Instrument.Lead,-25,-15,4),2,.5f,.3f,.5f,.3f,null,null,0);
    static AiAdjustment Single(BandChange c)=>Assert.Single(BandDesk.Describe(c,1,_=>false));

    [Fact]
    public void UnverifiedTransactionSeparatesFaderAndFxAndTheirLocks()
    {
        var rows=BandDesk.Describe(edit with{NextFader=.45f,NextSend=0},3,k=>k==LiveControl.Fx).ToArray();
        Assert.Equal(2,rows.Length);
        Assert.All(rows,r=>{Assert.False(r.Verified);Assert.Equal(3,r.Step);});
        Assert.False(rows[0].Locked);
        Assert.True(rows[1].Locked);
        Assert.Equal("−∞ dB",rows[1].After);
    }

    [Fact]
    public void ProcessorEditsUsePhysicalUnits()
    {
        var gate=new ThresholdStep(true,.5f,.5125f,0,0,0);
        var row=Single(edit with{Threshold=gate});
        Assert.Equal(LiveControl.GateThreshold,row.Control);
        Assert.Equal("-40 dB",row.Before);
        Assert.Equal("-39 dB",row.After);
        var time=Single(edit with{Timing=new(Knob.GateAttack,.25f,.5f,gate)});
        Assert.Equal("30 ms",time.Before);
        Assert.Equal("60 ms",time.After);
        Assert.Equal(LiveControl.GateAttack,time.Control);
    }

    [Fact]
    public void SharedFxIsNotAttributedToAnIndividualSinger()
    {
        var origin=new FxMark(3,1,1,true,200,.2f);
        var delay=Single(edit with{Shared=new(origin,origin with{Ms=250,Raw=.25f})});
        Assert.Equal("FX chung",delay.Target);
        Assert.Equal("250 ms",delay.After);
        var point=new RepeatMark(3,1,11,10,.1f);
        var repeat=Single(edit with{Repeat=new(point,point with{Percent=15,Raw=.15f})});
        Assert.Equal("FX chung",repeat.Target);
        Assert.Equal("10%",repeat.Before);
        Assert.Equal("15%",repeat.After);
    }
}
