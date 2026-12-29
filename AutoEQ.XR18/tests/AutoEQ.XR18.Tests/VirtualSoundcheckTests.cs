using NAudio.Wave;
using Xunit;

namespace AutoEQ.XR18.Tests;

public sealed class VirtualSoundcheckTests:IDisposable
{
    readonly DirectoryInfo dir=Directory.CreateTempSubdirectory("virtual-soundcheck-");
    readonly ConsoleMix console=new();
    readonly ChannelProcessing[] fx=Enumerable.Range(0,16).Select(_=>new ChannelProcessing()).ToArray();
    SoundcheckMix Mix(int count=1)=>new(console,fx,_=>.75f,(ch,slot)=>fx[ch-1].Send(slot-1,0),1,count);
    public void Dispose()=>dir.Delete(true);

    [Fact]
    public void ExpertClipUsesSelectedChannelAndSharedTime()
    {
        string file=Path.Combine(dir.FullName,"expert.wav");
        using(var w=new WaveFileWriter(file,new WaveFormat(48000,16,2)))
        {
            for(int i=0;i<5*48000;i++)
            {
                w.WriteSample(.125f);
                w.WriteSample(i<48000?0:.25f);
            }
        }
        var clip=ExpertClip.Read([file],48000,2,default);
        Assert.Equal(192000,clip.Mono.Length);
        Assert.Equal(-12.04,clip.Level,2);
        Assert.Equal(6.02,clip.Balance!.Value,2);
        Assert.Throws<IOException>(()=>ExpertClip.Read([file],0,3,default));
        Assert.Throws<OperationCanceledException>(()=>ExpertClip.Read([file],0,2,new CancellationToken(true)));
    }

    [Fact]
    public void SustainedChangesRequireConfirmationAndReleaseGradually()
    {
        var s=new SectionTracker();
        s.Observe(.01);
        s.Observe(.04);
        Assert.Equal(0,s.Advance(.5));
        s.Observe(.01);
        s.Observe(.04);
        s.Observe(.04);
        Assert.Equal("Cao trào",s.Label);
        Assert.Equal(-.5,s.Advance(.5));
        s.Observe(.025);
        s.Observe(.025);
        Assert.Equal("Cao trào",s.Label);
        Assert.Equal(-1,s.Advance(.5));
        s.Observe(.001);
        s.Observe(.001);
        Assert.Equal("Đoạn nhẹ",s.Label);
        Assert.Equal(-.5,s.Advance(.5));
        s.Observe(0);
        Assert.Equal("Khoảng nghỉ",s.Label);
        Assert.Equal(0,s.Advance(.5));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PassageTrimRampsOnlyInProcessedAudio(bool processed)
    {
        var r=new SoundcheckRenderer();
        var mix=Mix();
        var input=new float[24000];
        var output=new float[48000];
        void Play(float sample)
        {
            Array.Fill(input,sample);
            r.Render(input,1,output,mix,processed);
        }
        Play(.03f);
        Play(.1f);
        Play(.1f);
        double before=output[^2];
        Assert.True(before>0);
        Play(.1f);
        Assert.Equal(-.5,r.Passage.TrimDb,3);
        Assert.Equal(processed?-.5:0,20*Math.Log10(output[^2]/before),2);
        Play(.1f);
        Play(.1f);
        Play(.1f);
        Assert.Equal(-1.5,r.Passage.TrimDb,3);
    }

    string Write(string name,WaveFormat format,byte[] data)
    {
        var path=Path.Combine(dir.FullName,name+".wav");
        using var w=new WaveFileWriter(path,format);
        w.Write(data,0,data.Length);
        return path;
    }

    [Fact]
    public void StemsStayAlignedAcrossBlocksSeekAndShortTracks()
    {
        var a=new byte[1200];
        a[1025]=64;
        var b=new byte[1026];
        b[1025]=32;
        var f=new WaveFormat(48000,16,1);
        using var r=new SoundcheckRecording([Write("CH10",f,b),Write("CH2",f,a)]);
        Assert.Equal(600,r.Frames);
        Assert.Equal("CH2",r.Labels[0]);
        var buffer=new float[1024];
        Assert.Equal(512,r.Read(buffer));
        Assert.All(buffer,s=>Assert.Equal(0,s));
        Assert.Equal(88,r.Read(buffer));
        Assert.Equal(.5f,buffer[0]);
        Assert.Equal(.25f,buffer[1]);
        Assert.Equal(0,buffer[3]);
        Assert.Equal(0,r.Read(buffer));
        r.Seek(511);
        Assert.Equal(89,r.Read(buffer));
        Assert.Equal(.5f,buffer[2]);
        Assert.Equal(.25f,buffer[3]);
        r.Seek(590);
        Assert.Equal(10,r.Read(buffer));
        Assert.All(buffer.Take(20),v=>Assert.Equal(0,v));
    }

    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(32)]
    public void PcmPreservesSignedSamples(int bits)
    {
        int width=bits/8;
        var data=new byte[width*4];
        data[width-1]=64;
        data[width*2-1]=192;
        using var r=new SoundcheckRecording([Write("mix",new WaveFormat(48000,bits,2),data)]);
        var buffer=new float[4];
        Assert.Equal(2,r.Read(buffer));
        Assert.Equal(new[]{.5f,-.5f,0f,0f},buffer);
    }

    [Fact]
    public void Extensible24BitRecordingUsesFirstSixteenInputsAndExcludesReferences()
    {
        var data=new byte[18*3];
        data[16*3+2]=64;
        data[17*3+2]=64;
        using var r=new SoundcheckRecording([Write("desk",new WaveFormatExtensible(48000,24,18),data)]);
        var samples=new float[18];
        Assert.Equal(1,r.Read(samples));
        Assert.Equal(.5f,samples[17]);
        var output=new float[2];
        new SoundcheckRenderer().Render(samples,18,output,Mix(18),true);
        Assert.Equal(new float[2],output);
    }

    [Fact]
    public void ExtensibleFloatIsNotInterpretedAsSignedPcm()
    {
        byte[] data=new byte[4*16];
        BitConverter.GetBytes(-.375f).CopyTo(data,4*15);
        using var r=new SoundcheckRecording([Write("16ch",new WaveFormatExtensible(48000,32,16),data)]);
        var samples=new float[16];
        Assert.Equal(1,r.Read(samples));
        Assert.Equal(-.375f,samples[15]);
    }

    [Fact]
    public void RejectsMoreThanEighteenChannels()
    {
        var file=Write("wide",new WaveFormat(48000,16,19),new byte[38]);
        Assert.Throws<InvalidDataException>(()=>new SoundcheckRecording([file]));
    }

    [Fact]
    public void FloatRejectsCorruptSamples()
    {
        var file=Write("float",WaveFormat.CreateIeeeFloatWaveFormat(48000,1),BitConverter.GetBytes(float.NaN));
        using var r=new SoundcheckRecording([file]);
        Assert.Throws<InvalidDataException>(()=>r.Read(new float[1]));
    }

    [Fact]
    public void RefusesRateMismatchAndReleasesPreviouslyOpenedFiles()
    {
        string valid=Write("a",new WaveFormat(48000,16,1),[0,0]);
        string invalid=Write("b",new WaveFormat(44100,16,1),[0,0]);
        Assert.Throws<InvalidDataException>(()=>new SoundcheckRecording([valid,invalid]));
        using var exclusive=File.Open(valid,FileMode.Open,FileAccess.ReadWrite,FileShare.None);
    }

    [Fact]
    public void ABUsesTheSamePositionAndFadesBetweenDryAndCompressed()
    {
        fx[0].SetCompressor(-20,4,0);
        var render=new SoundcheckRenderer();
        var input=Enumerable.Repeat(.5f,1024).ToArray();
        var output=new float[2048];
        var mix=Mix();
        render.Render(input,1,output,mix,false);
        float dry=output[^1];
        Assert.Equal(.5/Math.Sqrt(2),dry,6);
        render.Render(input,1,output,mix,true);
        Assert.InRange(output[0],dry-.001f,dry);
        Assert.InRange(output[^1],.09f,.12f);
        render.Render(input,1,output,mix,false);
        Assert.Equal(dry,output[^1]);
    }

    [Fact]
    public void GateAndEqProcessSamplesWhileBypassStaysDry()
    {
        fx[0].SetGate(-20,40);
        var input=Enumerable.Repeat(.01f,2048).ToArray();
        var output=new float[4096];
        new SoundcheckRenderer().Render(input,1,output,Mix(),true);
        Assert.InRange(output[^1],.00006f,.00008f);
        fx[0].SetGate(-80,0);
        fx[0].SetBand(0,new(1000,-6,1));
        Array.Clear(input);
        input[0]=.5f;
        new SoundcheckRenderer().Render(input,1,output,Mix(),true);
        Assert.NotEqual(0,output[2]);
        new SoundcheckRenderer().Render(input,1,output,Mix(),false);
        Assert.Equal(0,output[2]);
    }

    [Fact]
    public void FxDelayReturnsOnlyInProcessedMix()
    {
        fx[0].SetSend(3,.75f);
        float[] input=new float[12001],output=new float[input.Length*2];
        input[0]=.5f;
        new SoundcheckRenderer().Render(input,1,output,Mix(),true);
        Assert.True(output[^1]>0);
        console.Returns[3].Mute=true;
        new SoundcheckRenderer().Render(input,1,output,Mix(),true);
        Assert.Equal(0,output[^1]);
    }

    [Fact]
    public void MainOverloadIsVisibleBeforeListeningVolumeAndOutputClamp()
    {
        var renderer=new SoundcheckRenderer();
        var mix=new SoundcheckMix(console,fx,_=>.75f,(_,_)=>0,.01,2);
        var output=new float[2];
        renderer.Render([.9f,.9f],2,output,mix,true);
        Assert.True(renderer.MainPeak>1);
        Assert.InRange(output[0],.01f,.02f);
        console.Main.Mute=true;
        renderer.Render([.9f,.9f],2,output,Mix(2),true);
        Assert.Equal(0,renderer.MainPeak);
    }

    [Fact]
    public void PanSoloMuteMasterAndPeakCeilingWorkInBothModes()
    {
        console.Channels[0].SetPan(-1);
        console.Channels[1].SetPan(1);
        float[] output=new float[2];
        foreach(bool after in new[]{false,true})
        {
            console.Main.Mute=false;
            console.Channels[0].Solo=true;
            console.Channels[0].Mute=false;
            new SoundcheckRenderer().Render([1,.4f],2,output,Mix(2),after);
            Assert.Equal(new[]{.95f,0},output);
            console.Channels[0].Mute=true;
            new SoundcheckRenderer().Render([1,.4f],2,output,Mix(2),after);
            Assert.Equal(new float[2],output);
            console.Main.Mute=true;
            console.Channels[0].Solo=false;
            new SoundcheckRenderer().Render([1,.4f],2,output,Mix(2),after);
            Assert.Equal(new float[2],output);
        }
    }
}
