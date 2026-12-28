using AutoEQ.Domain;
using Xunit;

namespace AutoEQ.Audio.Tests;

public class ChannelIdentityTests
{
    [Fact]
    public void EveryKnownInstrumentHasAGroupAndDefaultName()
    {
        foreach(var role in Enum.GetValues<Instrument>())
        {
            var channel=ChannelIdentity.Resolve(Instrument.Unknown,role,"");
            Assert.Equal(role.Name(),channel.Name);
            Assert.Equal(role==Instrument.Unknown,channel.Group==InstrumentGroup.Unknown);
        }
    }

    [Fact]
    public void CorrectionOverridesPredictionAndAutoRestoresIt()
    {
        var sample=new SoloResult(new(2,-21,-15),new(Instrument.Electric,.84),Instrument.Electric);
        var roles=new Instrument[16];
        roles[1]=Instrument.Kick;
        var corrected=Assert.Single(LiveScan.Confirm([sample],[sample],roles));
        Assert.Equal(Instrument.Electric,corrected.Vote.Kind);
        Assert.Equal(Instrument.Kick,corrected.Role);
        var identity=ChannelIdentity.Resolve(roles[1],sample.Vote.Kind,"  Trống 1 ");
        Assert.Equal("Trống 1",identity.Name);
        Assert.Equal(InstrumentGroup.Drums,identity.Group);
        roles[1]=Instrument.Unknown;
        var auto=Assert.Single(LiveScan.Confirm([sample],[sample],roles));
        Assert.Equal(Instrument.Electric,auto.Role);
        Assert.Equal(InstrumentGroup.Strings,ChannelIdentity.Resolve(roles[1],auto.Role,"").Group);
    }
}
