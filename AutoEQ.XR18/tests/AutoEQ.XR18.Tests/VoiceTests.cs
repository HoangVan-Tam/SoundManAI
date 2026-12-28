using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;

public class VoiceTests
{
    readonly Dynamics[] stats=[new(-55,-23,-13),new(-51,-18,-15)];
    readonly StageMemory memory=new(Directory.CreateTempSubdirectory().FullName,"demo",1);
    static BandSource[] Sources(bool confirmed=true)=>[new BandSource(1,Instrument.Lead,-26,-15,4)
        {Voice=new(VoiceIssue.Sibilance,VoiceSpace.Dry,confirmed,true,true)},new(2,Instrument.Electric,-21,-15,5)];
    Task Start(BandDesk desk,BandSource[] pair)=>desk.ArmProtected(pair,1,[new(1,1,0)],16,17,true,default,true,memory);
    [Fact]
    public async Task LimitedVocalPlanAndUndo()
    {
        using var wire=new MockStrip();
        using var desk=new BandDesk(null,"",wire);
        var pair=Sources();
        var initial=await wire.Controller(pair[0]).ReadAsync(default);
        await Start(desk,pair);
        var lead=desk.Snapshot(1)!;var guitar=desk.Snapshot(2)!;
        for(int i=0;i<10;i++)await desk.StepComplete(pair,stats,-14,-18,default);
        Assert.Equal("6800 Hz",desk.Snapshot(1)!.Eq);
        Assert.NotEqual(lead.Fx,desk.Snapshot(1)!.Fx);
        Assert.NotEqual(lead.Compressor,desk.Snapshot(1)!.Compressor);
        Assert.Equal(lead.Gate,desk.Snapshot(1)!.Gate);
        Assert.Equal(lead.Fader,desk.Snapshot(1)!.Fader);
        Assert.Equal(guitar with{Fader=desk.Snapshot(2)!.Fader,Explanation=desk.Snapshot(2)!.Explanation},desk.Snapshot(2));
        Assert.Equal(BandLevels.Label(BandLevels.Raw(-11.5)),desk.Snapshot(2)!.Fader);
        await desk.Undo(true,_=>{},default);
        Assert.True(initial.Same(await wire.Controller(pair[0]).ReadAsync(default)));
    }
    [Fact]
    public async Task ManualFaderSurvivesLiveUpdatesAndUndo()
    {
        using var desk=new BandDesk(null,"");
        var pair=Sources();
        await Start(desk,pair);
        for(int i=0;i<10;i++)await desk.StepComplete(pair,stats,-14,-18,default);
        Assert.NotEqual(.5f,desk.ConsoleFader(2));
        Assert.True(desk.TakeFader(2,.48f));
        for(int i=0;i<6;i++)await desk.StepComplete(pair,stats,-14,-18,default);
        Assert.Equal(.48f,desk.ConsoleFader(2));
        await desk.Undo(true,_=>{},default);
        Assert.Equal(.48f,desk.ConsoleFader(2));
        Assert.False(desk.Pending);
    }

    [Fact]
    public async Task ConfirmationAndLocks()
    {
        using var desk=new BandDesk(null,"");
        var pair=Sources(false);
        await Start(desk,pair);
        Assert.True(desk.TryLock(1,LiveControl.Fx));
        Assert.True(desk.TryLock(2,LiveControl.Fader));
        var before=desk.Snapshot(1)!;var music=desk.Snapshot(2)!;
        for(int i=0;i<5;i++)await desk.StepComplete(pair,stats,-15,-18,default);
        Assert.Equal(before.Eq,desk.Snapshot(1)!.Eq);
        Assert.Equal(before.Fx,desk.Snapshot(1)!.Fx);
        Assert.Equal(music.Fader,desk.Snapshot(2)!.Fader);
    }
    [Fact]
    public void SingerSeparatedFromRealAndOtherSingers()
    {
        string dir=Directory.CreateTempSubdirectory().FullName;
        var p=new SingerProfile("Mai / thử",Instrument.Backing,VoiceSpace.Dry,new(210,1,3,4,0,9));
        p.Save(dir,true);
        Assert.Equal(p,SingerProfile.Load(dir,true,p.Name));
        Assert.Throws<IOException>(()=>SingerProfile.Load(dir,false,p.Name));
        Assert.Throws<IOException>(()=>SingerProfile.Load(dir,true,"An"));
        Assert.Throws<IOException>(()=>(p with{Role=Instrument.Bass}).Save(dir,true));
    }
    [Fact]
    public void BoostNeedsThinOrDullAndMatchingRoom()
    {
        var v=new VoicePlan(VoiceIssue.Thin,VoiceSpace.Natural,true,false,false);
        Assert.True(v.Allows(-4));
        Assert.False(v.Allows(-7));
        Assert.False(v.Allows(4));
        Assert.False((v with{Confirmed=false}).Allows(-4));
        Assert.False((v with{Focus=VoiceIssue.Harsh}).Allows(-4));
    }

    [Fact]
    public async Task VocalLiftNeedsThreeFreshWindowsAndStopsAfterAlarm()
    {
        foreach(bool alarm in new[]{true,false})
        {
            using var desk=new BandDesk(null,"");
            var pair=Sources();
            pair[0]=pair[0] with{Excess=-4,Voice=new(VoiceIssue.Dull,VoiceSpace.Natural,true,false,false)};
            await Start(desk,pair);
            if(alarm){desk.FreezeMix();await desk.ResumeProtected(default);}
            for(int i=0;i<2;i++)await desk.StepComplete(pair,stats,-15,-18,default);
            Assert.Equal("Giữ",desk.Snapshot(1)!.Eq);
            await desk.StepComplete(pair,stats,-15,-18,default);
            Assert.Equal(alarm?"Giữ":"2500 Hz",desk.Snapshot(1)!.Eq);
            await desk.Undo(true,_=>{},default);
        }
    }
}
