using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;

public class SharedFxTests
{
    const string Decay="/fx/1/par/02",Time="/fx/2/par/02";
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DirectChangesRequireStableEvidenceAndUndo(bool locked)
    {
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        await d.PrepareShared(1,2,default);
        var original=(w.Values[Decay],w.Values[Time]);
        StageMemory memory=new(Directory.CreateTempSubdirectory().FullName,"demo",1);
        await d.ArmProtected([new(1,Instrument.Lead,-26,-15,4),new(2,Instrument.Electric,-21,-15,5)],
            1,[new(1,1,0)],16,17,true,default,true,memory,true);
        if(locked)Assert.True(d.TryLock(1,LiveControl.Fx));
        int guards=0;
        Task Tick(bool room=true,double? delay=450)=>d.FollowShared([new(1,VocalActivity.Singing,-19)],
            new("Hall",1.5,delay,-19),1,room,()=>guards++,default);
        await Tick(false,null);await Tick(false,null);await Tick();
        Assert.False(d.Pending);
        await Tick();
        if(locked){Assert.False(d.Pending);return;}
        Assert.Equal(2,guards);
        Assert.Equal((1950/3000f,525/3000f),(w.Values[Decay],w.Values[Time]));
        w.Values[Time]=.22f;
        await Assert.ThrowsAsync<IOException>(()=>d.VerifyShared(default));
        await Assert.ThrowsAsync<IOException>(()=>d.Undo(true,_=>{},default));
        Assert.Equal(.22f,w.Values[Time]);
        w.Values[Time]=525/3000f;
        await d.Undo(true,_=>{},default);
        Assert.Equal(original,(w.Values[Decay],w.Values[Time]));
    }

    [Fact]
    public async Task LearningRequiresDistinctValuesAndSlots()
    {
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        w.Values[Decay]=.3f;
        await d.LearnMark(1,2,false,1000,default);
        await Assert.ThrowsAsync<IOException>(()=>d.LearnMark(1,2,false,1200,default));
        await Assert.ThrowsAsync<IOException>(()=>d.PrepareShared(1,1,default));
        w.Values[Decay]=.4f;
        await d.LearnMark(1,2,false,1200,default);
        w.Values["/fx/2/insert"]=1;
        await Assert.ThrowsAsync<IOException>(()=>d.LearnMark(2,2,true,300,default));
        await Assert.ThrowsAsync<IOException>(()=>d.PrepareShared(1,2,default));
    }
}
