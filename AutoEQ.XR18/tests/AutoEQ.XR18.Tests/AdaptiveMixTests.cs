using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;

public class AdaptiveMixTests
{
    [Theory]
    [InlineData(false,true)]
    [InlineData(true,true)]
    [InlineData(false,false)]
    public void PriorityRespectsLocksAndBypass(bool locked,bool processed)
    {
        var console=new ConsoleMix();
        console.Channels[0].SetPan(-1);
        console.Channels[1].SetPan(1);
        var mix=new SoundcheckMix(console,[new(),new()],_=>.75f,(_,_)=>0,1,2,
            n=>n==1?Instrument.Lead:Instrument.Keys,_=>locked);
        var renderer=new SoundcheckRenderer();
        var data=new float[24000];
        var result=new float[24000];
        for(int i=0;i<data.Length;i+=2){data[i]=.05f;data[i+1]=.05f;}
        renderer.Render(data,2,result,mix,processed);
        Assert.Equal(!locked && processed?.8414:1,result[^1]/result[^2],3);
        for(int i=0;i<data.Length;i+=2)data[i]=0;
        for(int j=0;j<5;j++)renderer.Render(data,2,result,mix,processed);
        Assert.Equal(0,renderer.DuckDb,4);
        Assert.Equal(.05,result[^1],4);
    }

    [Theory]
    [InlineData(MonitorFocus.Voice,1,2)]
    [InlineData(MonitorFocus.Rhythm,2,3)]
    public void PersonalBusIsIsolated(MonitorFocus focus,int preferred,int other)
    {
        var mixer=new ConsoleMix();
        mixer.SetSend(1,0,.4f);
        mixer.SetSend(2,3,.3f);
        var roles=new Instrument[16];
        roles[0]=Instrument.Keys;roles[1]=Instrument.Lead;roles[2]=Instrument.Bass;roles[3]=Instrument.Acoustic;
        var plan=new PersonalMonitor("An",1,focus);
        var levels=Enumerable.Repeat(-25d,16).ToArray();
        var old=plan.Balance(mixer,3,roles,levels);
        Assert.Equal(.3f,old[2]);
        Assert.Equal(.4f,mixer.Send(1,0));
        Assert.True(mixer.Send(0,3)>mixer.Send(preferred,3));
        Assert.True(mixer.Send(preferred,3)>mixer.Send(other,3));
        Assert.Equal(0,mixer.Send(4,3));
        Assert.Equal(.75f,mixer.Main.Level);
    }
}
