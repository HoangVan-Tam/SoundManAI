using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;

public class CoordinatedFxTests
{
    [Fact]
    public async Task SharedTempoAndFeedbackButIndependentSends()
    {
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        await d.PrepareRack([1,2],default,true);
        var original=w.Values.ToArray();
        StageMemory memory=new(Directory.CreateTempSubdirectory().FullName,"demo",1);
        await d.ArmProtected([new(1,Instrument.Lead,-26,-15,4),new(2,Instrument.Backing,-21,-15,5)],
            1,[new(1,1,0),new(2,2,0)],16,17,true,default,true,memory,true);
        VoiceSpace[] spaces=new VoiceSpace[16];
        spaces[1]=VoiceSpace.Dry;
        Task Tick(double bpm=100)=>d.StepRack([new(1,VocalActivity.Singing,-20),new(2,VocalActivity.Singing,-24)],
            Genre.Bolero,new(bpm,.25),()=>{},default,spaces);
        await Tick();await Tick(0);await Tick();
        Assert.False(d.Pending);
        await Tick();
        Assert.Equal(0,w.Values["/ch/01/mix/09/level"]);
        Assert.Equal(750/3000f,w.Values["/fx/3/par/02"]);
        for(int i=0;i<14;i++)await Tick();
        Assert.Equal(450/3000f,w.Values["/fx/3/par/02"]);
        Assert.Equal(1700/3000f,w.Values["/fx/1/par/02"]);
        Assert.Equal(1200/3000f,w.Values["/fx/2/par/02"]);
        Assert.Equal(.10f,w.Values["/fx/3/par/05"]);
        Assert.Equal(-28,BandLevels.Db(w.Values["/ch/01/mix/09/level"]),2);
        Assert.Equal(-34,BandLevels.Db(w.Values["/ch/02/mix/09/level"]),2);
        Assert.Equal(-24,BandLevels.Db(w.Values["/ch/02/mix/08/level"]),2);
        await d.Undo(true,_=>{},default);
        foreach(var pair in original)Assert.Equal(pair.Value,w.Values[pair.Key]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedTimingHonorsLocksAndExternalEdits(bool locked)
    {
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        await d.PrepareRack([1],default,true);
        StageMemory memory=new(Directory.CreateTempSubdirectory().FullName,"demo",1);
        await d.ArmProtected([new(1,Instrument.Lead,-26,-15,4),new(2,Instrument.Electric,-21,-15,5)],
            1,[new(1,1,0)],16,17,true,default,true,memory,true);
        if(locked)Assert.True(d.TryLock(1,LiveControl.Fx));
        Task Tick()=>d.StepRack([new(1,VocalActivity.Speech,-30)],Genre.Pop,new(0,null),()=>{},default);
        await Tick();await Tick();
        Assert.Equal(!locked,d.Pending);
        if(!locked)Assert.Equal(1950/3000f,w.Values["/fx/2/par/02"]);
        w.Values["/fx/2/par/02"]=.38f;
        await Assert.ThrowsAsync<IOException>(Tick);
        if(!locked)await Assert.ThrowsAsync<IOException>(()=>d.Undo(true,_=>{},default));
        Assert.Equal(.38f,w.Values["/fx/2/par/02"]);
    }

    [Fact]
    public void SharedRoomChoosesShorterTargetForBacking()
    {
        VocalFxPlan Pick(Instrument role)=>VocalFxPlan.Choose(Genre.Acoustic,role,VocalActivity.Singing,new(100,.3),VoiceSpace.Natural)!;
        Assert.Equal(Pick(Instrument.Lead).Pick.Reverb,Pick(Instrument.Backing).Pick.Reverb);
        Assert.True(Pick(Instrument.Lead).DecayMs>Pick(Instrument.Backing).DecayMs);
        Assert.Equal(300d,Pick(Instrument.Lead).TimeMs);
    }
}
