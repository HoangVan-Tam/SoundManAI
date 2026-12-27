using AutoEQ.Application;
using AutoEQ.Domain;
using Xunit;

namespace AutoEQ.Audio.Tests;

public class AlignmentSetTests
{
    private static readonly AlignmentCapture Main=new(new(1,"uid","XR18",48000,18,18),
        new(SpeakerPath.MainLR,1,17,16,0,18),-54,[],-68,new([],44,-80));
    private static readonly AlignmentCapture Sub=Main with { Route=new(SpeakerPath.SubBus1,2,17,16,0,18) };
    private static readonly AlignmentCapture Both=Main with { Route=new(SpeakerPath.Combined,1,17,16,2,18) };

    [Fact]
    public void OnlyExplicitDistinctPortsReceiveStimulus()
    {
        Assert.Equal(1|(1<<17),Main.Route.OutputMask);
        Assert.Equal(2|(1<<17),Sub.Route.OutputMask);
        Assert.Equal(3|(1<<17),Both.Route.OutputMask);
        Assert.Equal(1,(Main.Route with {DryOutput=0}).OutputMask);
        Assert.Throws<ArgumentException>(()=>(Both.Route with {SecondOutput=1}).Validate());
        Assert.Throws<ArgumentException>(()=>(Both.Route with {SecondOutput=0}).Validate());
        Assert.Throws<ArgumentException>(()=>(Both.Route with {DryOutput=2}).Validate());
        Assert.Throws<ArgumentException>(()=>(Main.Route with {SecondOutput=2}).Validate());
    }

    [Fact]
    public void RequireCommonReferenceAndFreshCombinedRun()
    {
        var set=new AlignmentSet();
        set.Add(Main);
        set.Add(Sub);
        set.Add(Both);
        Assert.Same(Both.Trace,set.Get().Combined);
        set.Add(Main);
        Assert.Throws<ArgumentException>(()=>set.Get());
        foreach (var mismatch in new[] { Both with {Peak=-48},Both with {ReferenceDb=-70},
            Both with {Curve=[new(100,1)]},Both with {Route=Both.Route with {DryOutput=0}},
            Both with {Route=Both.Route with {Mic=15}},Both with {Device=Both.Device with {Uid="other"}} })
        {
            set.Add(mismatch);
            Assert.Throws<ArgumentException>(()=>set.Get());
        }
        set.Clear();
        Assert.Throws<ArgumentException>(()=>set.Get());
    }
}
