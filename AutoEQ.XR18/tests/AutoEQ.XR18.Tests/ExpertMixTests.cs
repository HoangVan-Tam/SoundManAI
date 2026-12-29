using AutoEQ.Domain;
using Xunit;

namespace AutoEQ.XR18.Tests;
public class ExpertMixTests
{
    readonly MixScope scope=new("Nhóm","Phòng","Ca sĩ","Rock","WAV");
    readonly MixSignal signal=new(Instrument.Lead,-26,-14,1,25,.9,-25);
    readonly double[] input=[-10,0,0,0,0,-18,-50,-24,-90,-90,-90,100,400,2000,8000];
    ExpertTake Example()
    {
        var after=input.ToArray();
        after[0]=-11;after[2]=-3;after[5]=-21;after[6]=-55;after[7]=-27;
        return new(Guid.NewGuid(),DateTimeOffset.UtcNow,scope,1,signal,input,after,new(),ExpertMix.Error(input,after));
    }
    [Fact]
    public void ApprovalAndReload()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var file=Path.Combine(folder.FullName,"approved.json");
            var sample=Example();
            Assert.Throws<InvalidDataException>(()=>ExpertMix.Approve(file,sample,false));
            Assert.Empty(ExpertMix.Load(file));
            ExpertMix.Approve(file,sample,true);
            Assert.Throws<InvalidOperationException>(()=>ExpertMix.Approve(file,sample,true));
            var learned=ExpertMix.Load(file);
            Assert.Single(learned);
            Assert.Equal(sample.After,learned[0].After);
            var ai=ExpertMix.Predict([],scope,signal,input,new());
            var trained=ExpertMix.Predict(learned,scope,signal,input,new());
            Assert.True(trained.Confidence>ai.Confidence);
            foreach(int i in new[]{0,2,5,6,7})Assert.True(trained.Values[i]<ai.Values[i]);
            Assert.True(ExpertMix.Error(trained.Values,sample.After)<ExpertMix.Error(ai.Values,sample.After));
        }
        finally{folder.Delete(true);}
    }
    [Fact]
    public void LearningCannotExceedEqLimitEvenWithARepeatedCut()
    {
        var room=signal with{Excess=4};
        var e=Example() with{Signal=room};
        var result=ExpertMix.Predict([e,e],scope,room,input,new());
        Assert.Equal(-1,result.Values[2]);
        Assert.Equal(0,input[2]);
    }
    [Fact]
    public void DifferentProfilesAndRolesNeverLeak()
    {
        var e=Example();
        foreach(var other in new[]{scope with{Band="A"},scope with{Venue="B"},scope with{Artist="C"},scope with{Origin="XR18"},scope with{Style="D"}})
            Assert.Equal(0,ExpertMix.Predict([e],other,signal,input,new()).Examples);
        Assert.Equal(0,ExpertMix.Predict([e],scope,signal with{Role=Instrument.Bass},input,new()).Examples);
        Assert.Equal(0,ExpertMix.Predict([e],scope,signal with{Level=-54},input,new()).Examples);
    }
    [Fact]
    public void PersonalityRespectsHeadroomAndClosedSends()
    {
        var taste=new MixTaste(1,1,1,1,1,1);
        var a=ExpertMix.Predict([],scope,signal,input,taste);
        Assert.True(a.Values[0]>input[0] && a.Values[1]>0 && a.Values[3]<0);
        Assert.Equal(-90,a.Values[8]);
        var hot=ExpertMix.Predict([],scope,signal with{Peak=-8},input,taste);
        Assert.All(Enumerable.Range(0,11),i=>Assert.True(hot.Values[i]<=input[i]));
        foreach(var s in new[]{signal with{Peak=-2},signal with{Role=Instrument.Unknown},signal with{Level=-65}})
            Assert.Equal(input,ExpertMix.Predict([],scope,s,input,taste).Values);
    }
}
