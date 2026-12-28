using Xunit;

namespace AutoEQ.XR18.Tests;

public class ChannelProcessingTests
{
    [Fact]
    public void DefaultIsTransparentAndChannelsAreIndependent()
    {
        var a=new ChannelProcessing();
        var b=new ChannelProcessing();
        a.SetBand(0,new(100,-5,2));
        a.SetCompressor(-20,4,2);
        a.SetGate(-40,20);
        a.SetSend(0,.4f);
        Assert.Equal(-65,b.Output(-65,100),6);
        Assert.Equal(-8,b.Output(-8,100),6);
        Assert.Equal(.2f,b.Send(0,.2f));
        Assert.Equal(-88,a.Output(-65,100),5);
        Assert.Equal(-16.25,a.Output(-8,100),5);
    }

    [Fact]
    public void EqCombinesFourDigitalBands()
    {
        var p=new ChannelProcessing();
        for(int i=0;i<4;i++)p.SetBand(i,new(1000,-2,4));
        Assert.Equal(-8,p.Eq(1000),6);
        Assert.InRange(Math.Abs(p.Eq(100)),0,.1);
        Assert.Throws<ArgumentOutOfRangeException>(()=>p.SetBand(1,new(1000,3,4)));
        Assert.Equal(-8,p.Eq(1000),6);
    }

    [Fact]
    public void DraggingEqCompensatesForOverlappingBandsAndRespectsLimits()
    {
        var p=new ChannelProcessing();
        p.SetBand(0,new(800,-3,1));
        double gain=p.GainAtTarget(1,800,-2);
        Assert.Equal(1,gain);
        p.SetBand(1,new(800,gain,1));
        Assert.Equal(-2,p.Eq(800),6);
        Assert.Equal(2,p.GainAtTarget(1,800,8));
        Assert.Equal(-6,p.GainAtTarget(1,800,-24));
    }

    [Fact]
    public void CompressionAndGateHaveSeparateThresholds()
    {
        var p=new ChannelProcessing();
        p.SetCompressor(-24,4,2);
        p.SetGate(-50,30);
        Assert.Equal(-22,p.Compress(-24));
        Assert.Equal(-19,p.Compress(-12));
        Assert.Equal(-50,p.Gate(-50));
        Assert.Equal(-81,p.Gate(-51));
        Assert.Equal(-79,p.Output(-51,1000));
    }

    [Fact]
    public void ManualSendOverridesOnlyTheSelectedFxIncludingExplicitOff()
    {
        var p=new ChannelProcessing();
        p.SetSend(3,0);
        Assert.Equal(0,p.Send(3,.6f));
        Assert.Equal(.6f,p.Send(2,.6f));
        var mix=new ConsoleMix();
        var input=new double[16];
        input[0]=1;
        var result=mix.Measure(input,(_,slot)=>p.Send(slot-1,.75f));
        Assert.Equal(0,result.FxReturns[3]);
        Assert.Equal(1,result.FxReturns[2]);
    }

    [Fact]
    public void InvalidEditsLeavePreviousSettingsUntouched()
    {
        var p=new ChannelProcessing();
        Assert.Throws<ArgumentOutOfRangeException>(()=>p.SetCompressor(-20,double.NaN,3));
        Assert.Throws<ArgumentOutOfRangeException>(()=>p.SetGate(-5,61));
        Assert.Throws<ArgumentOutOfRangeException>(()=>p.SetSend(0,float.PositiveInfinity));
        Assert.Equal(-18,p.Threshold);
        Assert.Equal(-50,p.GateThreshold);
        Assert.Equal(.3f,p.Send(0,.3f));
    }
}
