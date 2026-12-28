using Xunit;

namespace AutoEQ.XR18.Tests;

public class ConsoleMixTests
{
    readonly ConsoleMix mix=new();
    readonly double[] input=[1,2,..new double[14]];

    [Fact]
    public void PanSoloAndMuteRespectMonitorRouting()
    {
        mix.Channels[0].SetPan(-1);
        mix.Channels[1].SetPan(1);
        mix.SetSend(1,5,.75f);
        var both=mix.Measure(input,(_,_)=>0);
        Assert.Equal(1,both.Left);
        Assert.Equal(2,both.Right);
        mix.Channels[0].Solo=true;
        var solo=mix.Measure(input,(_,_)=>0);
        Assert.Equal(0,solo.Right);
        Assert.Equal(2,solo.Monitor[5]);
        Assert.Equal(0,solo.Monitor[0]);
        mix.Channels[0].Mute=true;
        mix.Buses[5].Mute=true;
        var muted=mix.Measure(input,(_,_)=>0);
        Assert.Equal(0,muted.Left);
        Assert.Equal(0,muted.Monitor[5]);
    }

    [Fact]
    public void FxReturnFeedsMainOnly()
    {
        mix.Channels[0].SetPan(-1);
        mix.Channels[1].Mute=true;
        mix.SetSend(0,0,.75f);
        mix.Buses[0].SetLevel(.5f);
        float Fx(int ch,int slot)=>ch==1 && slot==4?.75f:0;
        var wet=mix.Measure(input,Fx);
        Assert.True(wet.Right>0);
        Assert.Equal(1,wet.FxReturns[3]);
        Assert.Equal(0,wet.FxReturns[0]);
        mix.Returns[3].Mute=true;
        Assert.Equal(0,mix.Measure(input,Fx).Right);
        mix.Main.Mute=true;
        var muted=mix.Measure(input,Fx);
        Assert.Equal(0,muted.Left);
        Assert.Equal(Math.Pow(10,-.5),muted.Monitor[0],6);
    }

    [Fact]
    public void MonitorSendDoesNotChangeMainOrOtherBuses()
    {
        var original=mix.Measure(input,(_,_)=>0);
        mix.SetSend(0,2,.5f);
        var routed=mix.Measure(input,(_,_)=>0);
        Assert.Equal(original.Left,routed.Left);
        Assert.Equal(original.Right,routed.Right);
        Assert.True(routed.Monitor[2]>0);
        Assert.Equal(0,routed.Monitor[3]);
        mix.SetSend(0,2,0);
        Assert.Equal(0,mix.Measure(input,(_,_)=>0).Monitor[2]);
    }

    [Fact]
    public void RejectsInvalidManualLevels()
    {
        using var desk=new BandDesk(null,"");
        Assert.False(desk.TakeFader(1,float.NaN));
        Assert.False(desk.TakeFader(17,.5f));
        Assert.False(desk.TakeFader(2,1));
        Assert.Throws<ArgumentOutOfRangeException>(()=>mix.Main.SetLevel(.8f));
        Assert.Throws<ArgumentOutOfRangeException>(()=>mix.Channels[0].SetPan(-2));
        Assert.Throws<ArgumentOutOfRangeException>(()=>mix.SetSend(0,0,float.NaN));
    }
}
