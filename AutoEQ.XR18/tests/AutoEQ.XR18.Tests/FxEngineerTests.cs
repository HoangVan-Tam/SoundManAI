using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;

public class FxEngineerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SpeechRecoveryAndAlarm(bool alarm)
    {
        const string key="/ch/01/mix/07/level";
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        w.Values[key]=BandLevels.Raw(-22);
        StageMemory memory=new(Directory.CreateTempSubdirectory().FullName,"demo",1);
        await d.ArmProtected([new(1,Instrument.Lead,-26,-15,4),new(2,Instrument.Electric,-21,-15,5)],
            1,[new(1,1,0)],16,17,true,default,true,memory,true);
        int guards=0;
        Task Tick(VocalActivity a)=>d.StepFx([new(1,a,-19)],true,()=>guards++,default);
        await Tick(VocalActivity.Speech);
        await Tick(VocalActivity.Unknown);
        await Tick(VocalActivity.Speech);
        Assert.Equal(BandLevels.Raw(-22),w.Values[key]);
        await Tick(VocalActivity.Speech);
        Assert.Equal(-25,BandLevels.Db(w.Values[key]),2);
        if(alarm){d.FreezeMix();await d.ResumeProtected(default);}
        for(int i=0;i<4;i++)await Tick(VocalActivity.Singing);
        Assert.Equal(alarm?-25:-22,BandLevels.Db(w.Values[key]),2);
        Assert.Equal(alarm?0:2,guards);
        await d.Undo(true,_=>{},default);
        Assert.Equal(-22,BandLevels.Db(w.Values[key]),2);
    }

    [Fact]
    public void PresetsAreScoped()
    {
        string root=Directory.CreateTempSubdirectory().FullName;
        var p=new FxPreset("An",Genre.Ballad,Instrument.Backing,VoiceSpace.Dry,2);
        p.Save(root,true);
        Assert.Equal(p,FxPreset.Load(root,true,"An",Genre.Ballad));
        Assert.Throws<IOException>(()=>FxPreset.Load(root,false,"An",Genre.Ballad));
        Assert.Throws<IOException>(()=>FxPreset.Load(root,true,"An",Genre.Pop));
    }
}
