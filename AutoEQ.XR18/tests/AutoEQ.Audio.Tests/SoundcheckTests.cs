using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.Audio.Tests;

public class SoundcheckTests
{
    static float[] Samples(float lead=.1f,float other=.001f)
    {
        var data=new float[18*RoomFusion.Frames];
        for(int j=0;j<data.Length;j+=18){data[j]=lead;data[j+1]=other;data[j+15]=.12f;}
        return data;
    }

    [Fact]
    public void ReservedTapsAndQuietInputsAreNotSources()
    {
        var data=Samples();
        var levels=Soundcheck.Levels(data);
        Assert.Equal(-20,levels[0].Peak,3);
        Assert.Equal([1],Soundcheck.Detect(levels,16,17,[18]));
        Assert.Empty(Soundcheck.Detect(levels,16,17,[1]));
        Assert.Empty(Soundcheck.Detect(levels,1,16,[]));
        data[33]=float.NaN;
        Assert.Throws<IOException>(()=>Soundcheck.Levels(data));
        Assert.Throws<IOException>(()=>Soundcheck.Levels([1]));
    }
    [Fact]
    public void SoloUsesCorrectInputAndManualOverride()
    {
        var solo=Soundcheck.Solo(Samples(),1,[1,2],Instrument.Backing,x=>{
            Assert.Equal(RoomFusion.Frames,x.Length);Assert.Equal(.1f,x[0]);return new(Instrument.Lead,.8);
        });
        Assert.Equal(Instrument.Backing,solo.Role);
        Assert.Equal(Instrument.Lead,solo.Vote.Kind);
        Assert.Contains("Giữ Gain",solo.Meter.Gain);
    }

    [Theory]
    [InlineData(.1f,.09f)]
    [InlineData(.3f,.001f)]
    [InlineData(.0001f,0)]
    public void RejectsBleedHotAndSilent(float lead,float other)
    {
        Assert.Throws<IOException>(()=>Soundcheck.Solo(Samples(lead,other),1,[1,2],Instrument.Unknown,_=>new(Instrument.Lead,.8)));
    }
    [Fact]
    public void MissingSpectrumNeverClaimsImprovement()
    {
        RoomRow lead=new(new(1,Instrument.Lead,-24,-15,4),new(Instrument.Lead,.8),15,new(-60,-25,-15));
        RoomFrame f=new(-25,-31,330,[lead],-14,-17);
        Assert.Contains("thiếu phổ",Soundcheck.Compare(f,f with{Rows=[lead with{Points=0}]}));
        Assert.Throws<IOException>(()=>Soundcheck.Compare(f,f with{Valid=0}));
        Assert.Throws<IOException>(()=>Soundcheck.Compare(f,f with{Rows=[]}));
    }
}
