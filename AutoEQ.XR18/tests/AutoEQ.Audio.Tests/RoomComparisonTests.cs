using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.Audio.Tests;

public class RoomComparisonTests
{
    [Theory]
    [InlineData(Instrument.Electric,Instrument.Kick,130,Genre.Rock)]
    [InlineData(Instrument.Acoustic,Instrument.Lead,0,Genre.Acoustic)]
    [InlineData(Instrument.Keys,Instrument.Lead,78,Genre.Ballad)]
    [InlineData(Instrument.Bass,Instrument.Kick,115,Genre.Pop)]
    public void SuggestsWithoutChangingStyle(Instrument a,Instrument b,int bpm,Genre expected)
        =>Assert.Equal(expected,StyleHint.Detect([a,b],bpm)?.Genre);

    [Theory]
    [InlineData(VocalActivity.Speech,-21,135,false,0)]
    [InlineData(VocalActivity.Singing,-21,135,false,1)]
    [InlineData(VocalActivity.Singing,-21,85,false,0)]
    [InlineData(VocalActivity.Singing,-14,85,false,3)]
    [InlineData(VocalActivity.Singing,-14,85,true,6)]
    public void ExpressionFollowsPhraseAndTempo(VocalActivity activity,double peak,double tempo,bool quiet,double cut)
    {
        var row=new RoomRow(new(1,Instrument.Lead,-30,peak,0),new(Instrument.Lead,.9),20,new(-55,-30,-15)){EndsQuiet=quiet};
        var cue=FxAnalysis.Expression(row,activity,-20,tempo);
        Assert.Equal(cut,cue.SendCut);
        Assert.Equal(quiet,cue.Pause);
        Assert.Equal(quiet?VocalActivity.Unknown:activity,cue.Activity);
    }

    [Fact]
    public void InsufficientEvidence()
    {
        Assert.Null(StyleHint.Detect([Instrument.Unknown,Instrument.Lead],120));
        Assert.Null(StyleHint.Detect([Instrument.Keys,Instrument.Kick],0));
        Assert.Null(RoomReading.From(Enumerable.Range(1,200).Select(i=>new MusicBin(i*10,10,0,0,false)),.2));
    }

    [Fact]
    public void DetectsResonanceAndAudienceChange()
    {
        var bins=Enumerable.Range(10,900).Select(i=>new MusicBin(i*10,i is >=100 and <106?6:0,0,.95,true)).ToArray();
        var empty=RoomReading.From(bins,.45)!;
        Assert.InRange(empty.PeakHz,980,1080);
        Assert.True(empty.PeakDb>=3);
        var occupied=RoomReading.From(bins.Select(b=>b.Hz>=2000?b with{Db=-4}:b),.25)!;
        Assert.Equal(-4,occupied.High);
        Assert.Equal(empty.Mid,occupied.Mid);
        Assert.Contains("-4",occupied.Compare(empty));
        Assert.Contains("Vang",occupied.Compare(empty));
        Assert.DoesNotContain("Vang",(occupied with{Tail=null}).Compare(empty));
    }
}
