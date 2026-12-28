using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.XR18.Tests;

public class StudioTests
{
    [Fact]
    public void MatchRespectsAmbiguityAndMode()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var sample=new VoiceSample(185,4,-5,2,1,8);
            var profile=new SingerProfile("Minh",Instrument.Lead,VoiceSpace.Natural,sample);
            profile.Save(dir.FullName,true);
            Assert.Null(SingerProfile.Match(dir.FullName,false,sample));
            Assert.Equal(profile,SingerProfile.Match(dir.FullName,true,sample with{Pitch=192}));
            Assert.Null(SingerProfile.Match(dir.FullName,true,sample with{Pitch=450}));
            (profile with{Name="Bình"}).Save(dir.FullName,true);
            Assert.Null(SingerProfile.Match(dir.FullName,true,sample));
        }
        finally{dir.Delete(true);}
    }

    [Fact]
    public void MoodRespectsRoomTail()
    {
        var room=new FxAcoustics(100,.2);
        var fx=VocalFxPlan.Choose(Genre.Ballad,Instrument.Lead,VocalActivity.Singing,room,VoiceSpace.Natural)!;
        Assert.True(fx.Adapt(Feel.Gentle,room).DecayMs>fx.DecayMs);
        Assert.True(fx.Adapt(Feel.Energetic,room).TimeMs<fx.TimeMs);
        var live=fx.Adapt(Feel.Gentle,new(100,.65));
        Assert.True(live.ReverbDb<fx.ReverbDb && live.DelayDb<fx.DelayDb);
        Assert.Equal(fx.DecayMs,live.DecayMs);
    }

    [Fact]
    public void SongTrimResetsAcrossSilenceAndNeverBoosts()
    {
        var level=new SongLevel();
        void Play(double amplitude,int seconds)
        {
            for(int i=0;i<seconds*48000;i++)
            {
                var x=amplitude*Math.Sin(2*Math.PI*i/48);
                level.Tick(x,x);
            }
        }
        Play(.5,7);
        Assert.InRange(level.Loudness!.Value,-7,-5);
        Assert.Equal(-6,level.TrimDb,3);
        Play(0,6);
        Assert.Null(level.Loudness);
        Play(.015,4);
        Assert.Equal(0,level.TrimDb);
    }

    static SoundcheckMix Mix()=>new(new(),[new(),new()],_=>.75f,(_,_)=>0,1,2,_=>Instrument.Lead);
    [Theory]
    [InlineData(15,true)]
    [InlineData(-9,false)]
    [InlineData(0,true)]
    public void StableMicPairRestoresCoherence(int delay,bool inverted)
    {
        var random=new Random(43);
        // Band-limit the excitation. Unfiltered low-level white noise triggers the noise guard.
        var source=Enumerable.Range(0,24001).Select(_=>(float)(.16*random.NextDouble()-.08)).ToArray();
        var x=Enumerable.Range(0,24000).Select(i=>(source[i]+source[i+1])*.5f).ToArray();
        var y=x.Select((_,i)=>x[(i-delay+x.Length)%x.Length]*(inverted?-1:1)).ToArray();
        Assert.Equal(new MicOffset(delay,inverted),MicOffset.Find(x,y));
        var data=new float[48000];
        for(int i=0;i<x.Length;i++){data[2*i]=x[i];data[2*i+1]=y[i];}
        var r=new SoundcheckRenderer(true);
        var result=new float[data.Length];
        for(int i=0;i<3;i++)r.Render(data,2,result,Mix(),true);
        Assert.Contains("Bù pha",r.Report);
        Assert.True(result.Skip(4000).Average(v=>v*v)>.0014);
    }

    [Fact]
    public void HumIsFilteredOnlyOnProcessedPath()
    {
        var data=new float[48000];
        for(int i=0;i<24000;i++)data[2*i]=(float)(.1*Math.Sin(2*Math.PI*50*i/48000));
        var r=new SoundcheckRenderer(true);
        var result=new float[data.Length];
        for(int i=0;i<4;i++)r.Render(data,2,result,Mix(),true);
        Assert.Contains("Ù 50",r.Report);
        Assert.True(result.Skip(20000).Max(x=>Math.Abs(x))<.005);
        r.Render(data,2,result,Mix(),false);
        Assert.True(result.Skip(20000).Max(x=>Math.Abs(x))>.06);
    }
}
