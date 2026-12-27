using AutoEQ.Domain;
using Xunit;

namespace AutoEQ.XR18.Tests;
public class OneTouchTests
{
    readonly BandSource[] pair=[new(1,Instrument.Lead,-26,-15,0),new(2,Instrument.Electric,-21,-15,0)];
    readonly StageMemory memory=new(Directory.CreateTempSubdirectory().FullName,"demo",1);

    [Fact]
    public async Task MutedInputBlocksSetupBeforeAnyFxWrites()
    {
        using var w=new MockStrip();
        using var desk=new BandDesk(null,"",w);
        w.Values["/ch/02/mix/on"]=0;
        await Assert.ThrowsAsync<IOException>(()=>desk.CheckIntegratedInputs(pair,[new(1,1,0)],16,17,memory,default));
        Assert.False(desk.HasSetup);
        Assert.False(desk.Pending);
        Assert.Single(w.Values);
    }

    [Fact]
    public async Task CheckSetupReuseAndRestore()
    {
        using var w=new MockStrip();
        using var desk=new BandDesk(null,"",w);
        for(int i=0;i<2;i++)
        {
            await desk.CheckIntegratedInputs(pair,[new(1,1,0)],16,17,memory,default);
            Assert.False(desk.Pending);
            Assert.Equal(i==1,desk.HasSetup);
            if(!desk.HasSetup)await desk.ConfigureFx([1],true,_=>{},default);
            await desk.LoadAutoRack([1],default);
            await desk.PrepareRack([1],default,true);
            await desk.ArmIntegrated(pair,[new(1,1,0)],16,17,true,memory,default);
            for(int j=0;j<4;j++)
                await desk.StepIntegrated(pair,[new(-56,-22,-17),new(-51,-18,-15)],-14,-18,
                    [new(1,VocalActivity.Singing,-19)],Genre.Ballad,new(100,.32),new VoiceSpace[16],()=>{},default);
            Assert.True(desk.Pending);
            await desk.Undo(true,_=>{},default);
        }
        await Assert.ThrowsAsync<IOException>(()=>desk.LoadAutoRack([2],default));
        await desk.RestoreSetup(true,_=>{},default);
        Assert.False(desk.HasSetup);
    }
}
