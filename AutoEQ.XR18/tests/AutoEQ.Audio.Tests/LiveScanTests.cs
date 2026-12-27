using AutoEQ.Domain;
using Xunit;

namespace AutoEQ.Audio.Tests;

public class LiveScanTests
{
    static SoloResult Vote(int n,Instrument role,double level=-30,double score=.8)=>
        new(new(n,level,-15),new(role,score),role);

    [Fact]
    public void ReservedAndUncheckedPortsNeverEnterMix()
    {
        Assert.Equal(new[]{1,3},LiveScan.Candidates([1,3,4,5,6],5,4,[6,18]));
        Assert.Throws<IOException>(()=>LiveScan.Candidates([1],16,17,[16]));
        Assert.Throws<IOException>(()=>LiveScan.Candidates([16],16,17,[]));
    }

    [Fact]
    public void SimultaneousSourcesStaySeparate()
    {
        float[] samples=new float[RoomFusion.Frames*18];
        for(int i=0;i<RoomFusion.Frames;i++)
        {
            samples[i*18]=.06f;samples[i*18+1]=-.05f;samples[i*18+15]=.18f;
        }
        var rows=LiveScan.Read(samples,[1,2,3],x=>new(x[0]>0?Instrument.Keys:Instrument.Lead,.8),default);
        Assert.Equal(new[]{Instrument.Keys,Instrument.Lead},rows.Select(r=>r.Role));
        samples[0]=.9f;
        Assert.Throws<IOException>(()=>LiveScan.Read(samples,[1],_=>new(Instrument.Lead,.8),default));
    }

    [Fact]
    public void IgnoreWeakUnknownChangedAndMissingSources()
    {
        SoloResult[] first=[Vote(1,Instrument.Speech),Vote(2,Instrument.Keys),Vote(3,Instrument.Snare),Vote(4,Instrument.Lead)];
        SoloResult[] second=[Vote(1,Instrument.Speech,score:.15),Vote(2,Instrument.Kick),Vote(3,Instrument.Snare),
            Vote(5,Instrument.Unknown),Vote(6,Instrument.Bass)];
        Assert.Equal(3,Assert.Single(LiveScan.Confirm(first,second,new Instrument[16])).Meter.Usb);
    }

    [Fact]
    public void ManualRolesTakePriorityOverRelativeLevel()
    {
        SoloResult[] rows=[Vote(1,Instrument.Lead,-31),Vote(2,Instrument.Lead,-24),Vote(3,Instrument.Unknown)];
        Instrument[] manual=new Instrument[16];
        Assert.Equal(new[]{Instrument.Backing,Instrument.Lead},LiveScan.Confirm(rows,rows,manual).Select(r=>r.Role));
        manual[0]=Instrument.Lead;manual[2]=Instrument.Playback;
        Assert.Equal(new[]{Instrument.Lead,Instrument.Backing,Instrument.Playback},
            LiveScan.Confirm(rows,rows,manual).Select(r=>r.Role));
    }
}
