using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.Audio.Tests;

public class InstrumentTests
{
    [Theory]
    [InlineData(1,Instrument.Lead)]
    [InlineData(3,Instrument.Kick)]
    [InlineData(4,Instrument.Snare)]
    [InlineData(5,Instrument.Bass)]
    [InlineData(6,Instrument.Acoustic)]
    [InlineData(8,Instrument.Cymbals)]
    [InlineData(9,Instrument.Unknown)]
    [InlineData(17,Instrument.Keys)]
    public void ExampleUsesSpectrumAndEnvelope(int channel,Instrument expected)
        =>Assert.Equal(expected,InstrumentScan.Example(channel).Guess().Kind);
    [Fact]
    public void SilenceAndUnconfirmedSourcesCannotBeMixed()
    {
        Assert.Throws<IOException>(()=>InstrumentScan.Example(13).Source(13,Instrument.Lead));
        var singer=InstrumentScan.Example(1);
        Assert.Throws<IOException>(()=>singer.Source(1,Instrument.Unknown));
        Assert.Equal(300,singer.Source(1,Instrument.Lead).Cut!.Hz);
        Assert.Null(singer.Source(1,Instrument.Electric).Cut);
    }
}
