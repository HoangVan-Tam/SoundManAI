using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;

public class AutoFxSetupTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FullCycleWithStereoReadback(bool keep)
    {
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        w.Values["/fx/1/type"]=16;
        w.Values["/rtn/3/mix/on"]=0;
        await w.Put("/fx/1/par/01",new(1,true),default);
        await d.ConfigureFx([1],true,_=>{},default);
        Assert.Equal(0,w.Values["/rtn/3/mix/on"]);
        Assert.Equal(11,w.Values["/fx/4/type"]);
        Assert.Equal(10,w.Values["/fx/3/type"]);
        Assert.Equal(3,w.Values["/fx/2/type"]);
        Assert.Equal(0,w.Values["/fx/1/type"]);
        await d.LoadAutoRack([1],default);
        await d.PrepareRack([1],default,true);
        StageMemory memory=new(Directory.CreateTempSubdirectory().FullName,"demo",1);
        await d.ArmIntegrated([new(1,Instrument.Lead,-26,-15,0),new(2,Instrument.Electric,-21,-15,5)],
            [new(1,1,0)],16,17,true,memory,default);
        for(int i=0;i<16;i++)
            await d.StepIntegrated([new(1,Instrument.Lead,-26,-15,0),new(2,Instrument.Electric,-21,-15,5)],
                [new(-56,-22,-17),new(-51,-18,-15)],-14,-18,[new(1,VocalActivity.Singing,-20)],Genre.Bolero,
                new(100,.25),new VoiceSpace[16],()=>{},default);
        Assert.Equal(.15f,w.Values["/fx/3/par/10"]);
        Assert.Equal(.15f,w.Values["/fx/3/par/11"]);
        Assert.True(w.Values["/ch/01/mix/09/level"]>0);
        await Assert.ThrowsAsync<IOException>(()=>d.RestoreSetup(true,_=>{},default));
        if(keep)
        {
            await d.KeepAutoFx(true,default);
            await d.LoadAutoRack([1],default);
            await d.PrepareRack([1],default,true);
        }
        else await d.Undo(true,_=>{},default);
        await d.RestoreSetup(true,_=>{},default);
        Assert.False(d.HasSetup);
        Assert.Equal(16,w.Values["/fx/1/type"]);
        Assert.Equal(new FxNumber(1,true),await w.Get("/fx/1/par/01",default));
    }

    [Fact]
    public async Task WrongPhysicalScaleLeavesMutedAndRecoverable()
    {
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        w.NodeOverride=(key,fields)=>{
            if(key=="/fx/2/par" && w.Values.GetValueOrDefault("/fx/2/type")==3)fields[1]="9.72";
            return fields;
        };
        await Assert.ThrowsAsync<IOException>(()=>d.ConfigureFx([1],true,_=>{},default));
        Assert.True(d.HasSetup);
        for(int i=1;i<=4;i++)Assert.Equal(0,w.Values[$"/rtn/{i}/mix/on"]);
        await Assert.ThrowsAsync<IOException>(()=>d.LoadAutoRack([1],default));
        await d.RestoreSetup(true,_=>{},default);
        for(int i=1;i<=4;i++)Assert.Equal(1,w.Values[$"/rtn/{i}/mix/on"]);
    }

    [Theory]
    [InlineData("/fx/4/insert")]
    [InlineData("/rtn/2/mix/10/level")]
    [InlineData("/config/chlink/1-2")]
    public async Task UnsafeRoutingStopsBeforeWrite(string key)
    {
        using var w=new MockStrip();
        using var d=new BandDesk(null,"",w);
        w.Values[key]=1;
        await Assert.ThrowsAsync<IOException>(()=>d.ConfigureFx([1],true,_=>{},default));
        Assert.False(d.HasSetup);
        Assert.Single(w.Values);
    }

    [Fact]
    public async Task ReopenAndRefuseManualDrift()
    {
        var folder=Directory.CreateTempSubdirectory().FullName;
        var mixer=new Mixer("127.0.0.1","demo","XR18","1.25");
        using var w=new MockStrip();
        using(var d=new BandDesk(mixer,folder,w))
        {
            await Assert.ThrowsAsync<IOException>(()=>d.ConfigureFx([1],false,_=>{},default));
            await d.ConfigureFx([1],true,_=>{},default);
        }
        using var next=new BandDesk(mixer,folder,w);
        await next.LoadAutoRack([1],default);
        w.Values["/fx/3/par/11"]=.38f;
        await Assert.ThrowsAsync<IOException>(()=>next.RestoreSetup(true,_=>{},default));
        Assert.Equal(.38f,w.Values["/fx/3/par/11"]);
    }

    [Fact]
    public async Task DamagedFxBackupCannotMuteReturnsOrOverwriteLevels()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var mixer=new Mixer("127.0.0.1","demo","XR18","1.25");
            using var w=new MockStrip();
            using var desk=new BandDesk(mixer,folder.FullName,w);
            await desk.ConfigureFx([1],true,_=>{},default);
            var file=Assert.Single(folder.GetFiles("*.fx49"));
            var json=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file.FullName))!;
            Assert.True(json["Initial"]!.AsObject().Remove("/rtn/4/mix/fader"));
            File.WriteAllText(file.FullName,json.ToJsonString());
            var before=w.Values.ToArray();
            await Assert.ThrowsAsync<IOException>(()=>desk.RestoreSetup(true,_=>{},default));
            Assert.Equal(before,w.Values.ToArray());
            Assert.True(desk.HasSetup);
        }
        finally{folder.Delete(true);}
    }

    [Fact]
    public void NodeTranscript()
    {
        var packet=new Osc("/node","/fx/2/par 20 1.57 60 5k74 25 0.0\n").Encode();
        Assert.Equal(1.57,AutoFxMap.Display(StripWire.DecodeNode(packet,"/fx/2/par"),2));
        Assert.Throws<IOException>(()=>StripWire.DecodeNode(packet,"/fx/1/par"));
    }
}
