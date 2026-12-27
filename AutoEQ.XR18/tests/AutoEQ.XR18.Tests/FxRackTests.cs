using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;

public class FxRackTests
{
    [Fact]
    public void DecisionsRespectVoiceAndSpace()
    {
        FxSelection? Pick(Genre g,Instrument role,double bpm,double tail)=>
            FxSelection.Choose(g,role,VocalActivity.Singing,new(bpm,tail));
        Assert.Equal(new FxSelection(1,4,20),Pick(Genre.Ballad,Instrument.Lead,100,.2));
        Assert.Equal(new FxSelection(2,3,15),Pick(Genre.Ballad,Instrument.Backing,100,.2));
        Assert.Equal(new FxSelection(2,3,0),Pick(Genre.Rock,Instrument.Lead,145,.6));
        Assert.Null(Pick(Genre.Pop,Instrument.Lead,0,.2));
        Assert.Equal(new FxSelection(2,0,0),Pick(Genre.Pop,Instrument.Speech,135,.5));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SwitchingAndUndo(bool locked)
    {
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        await d.PrepareRack([1],default);
        var original=w.Values.ToArray();
        StageMemory memory=new(Directory.CreateTempSubdirectory().FullName,"demo",1);
        await d.ArmProtected([new(1,Instrument.Lead,-26,-15,4),new(2,Instrument.Electric,-21,-15,5)],
            1,[new(1,1,0)],16,17,true,default,true,memory,true);
        if(locked)Assert.True(d.TryLock(1,LiveControl.Fx));
        Task Tick(VocalActivity a)=>d.StepRack([new(1,a,-19)],Genre.Ballad,new(100,.25),()=>{},default);
        await Tick(VocalActivity.Speech);
        await Tick(VocalActivity.Unknown);
        await Tick(VocalActivity.Speech);
        Assert.False(d.Pending);
        await Tick(VocalActivity.Speech);
        if(locked){Assert.False(d.Pending);return;}
        Assert.Equal(.15f,w.Values["/fx/4/par/05"]);
        Assert.Equal(0,w.Values["/ch/01/mix/07/level"]);
        Assert.Equal(0,w.Values["/ch/01/mix/10/level"]);
        await Tick(VocalActivity.Singing);
        await Tick(VocalActivity.Singing);
        Assert.Equal(.20f,w.Values["/fx/4/par/05"]);
        Assert.True(w.Values["/ch/01/mix/07/level"]>0);
        Assert.Equal(0,w.Values["/ch/01/mix/08/level"]);
        Assert.True(w.Values["/ch/01/mix/10/level"]>0);
        var sent=w.Values["/ch/01/mix/10/level"];
        d.FreezeMix();await d.ResumeProtected(default);
        await Tick(VocalActivity.Singing);await Tick(VocalActivity.Singing);
        Assert.Equal(sent,w.Values["/ch/01/mix/10/level"]);
        w.Values["/fx/4/par/05"]=.14f;
        await Assert.ThrowsAsync<IOException>(()=>Tick(VocalActivity.Singing));
        await Assert.ThrowsAsync<IOException>(()=>d.Undo(true,_=>{},default));
        Assert.Equal(.14f,w.Values["/fx/4/par/05"]);
        w.Values["/fx/4/par/05"]=.20f;
        await d.Undo(true,_=>{},default);
        foreach(var (key,value) in original)Assert.Equal(value,w.Values[key]);
    }

    [Fact]
    public async Task SharedDelayRespectsBackingLimit()
    {
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        await d.PrepareRack([1,2],default);
        StageMemory memory=new(Directory.CreateTempSubdirectory().FullName,"demo",1);
        await d.ArmProtected([new(1,Instrument.Lead,-26,-15,4),new(2,Instrument.Backing,-21,-15,5)],
            1,[new(1,1,0),new(2,2,0)],16,17,true,default,true,memory,true);
        for(int i=0;i<5;i++)
            await d.StepRack([new(1,VocalActivity.Singing,-19),new(2,VocalActivity.Singing,-21)],
                Genre.Bolero,new(90,.2),()=>{},default);
        Assert.Equal(.10f,w.Values["/fx/3/par/05"]);
        Assert.Equal(0,w.Values["/fx/4/par/05"]);
        Assert.True(w.Values["/ch/01/mix/07/level"]>0);
        Assert.Equal(0,w.Values["/ch/02/mix/07/level"]);
        Assert.True(w.Values["/ch/02/mix/08/level"]>0);
    }

    [Fact]
    public async Task RejectBadCalibration()
    {
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        await Assert.ThrowsAsync<IOException>(()=>d.LearnRepeat(3,5,21,default));
        await d.LearnRepeat(3,5,0,default);
        await Assert.ThrowsAsync<IOException>(()=>d.LearnRepeat(3,5,5,default));
        w.Values["/fx/3/par/05"]=.1f;
        await Assert.ThrowsAsync<IOException>(()=>d.LearnRepeat(3,6,5,default));
        await d.LearnRepeat(3,5,10,default);
        await Assert.ThrowsAsync<IOException>(()=>d.PrepareRack([1],default));
    }
}
