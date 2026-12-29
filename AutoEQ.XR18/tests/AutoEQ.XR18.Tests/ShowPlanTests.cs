using AutoEQ.Domain;
using Xunit;

namespace AutoEQ.XR18.Tests;

public class ShowPlanTests
{
    readonly ShowSong first=new("Bài đầu",Genre.Bolero,88,VoiceSpace.Spacious,60);
    readonly ShowSong second=new("Bài hai",Genre.Rock,140,VoiceSpace.Dry,0);
    [Fact]
    public void SavesOrderAndRejectsInvalidEditsBeforeReplacing()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            string file=Path.Combine(folder.FullName,"demo.json");
            ShowPlan.Save(file,[second,first]);
            foreach(var invalid in new[]{first with{Seconds=-1},first with{Seconds=1},first with{Bpm=181},
                    first with{Name=" "},first with{Genre=(Genre)999},first with{Space=(VoiceSpace)999}})
                Assert.Throws<InvalidDataException>(()=>ShowPlan.Save(file,[invalid]));
            Assert.Equal(new[]{second,first},ShowPlan.Load(file));
        }
        finally{folder.Delete(true);}
    }
    [Fact]
    public void AdvanceHonorsManualAndFinalSongsAndNeverSkips()
    {
        ShowSong[] set=[first,second,first];
        Assert.Equal(0,ShowPlan.Advance(set,0,59.9,true));
        Assert.Equal(0,ShowPlan.Advance(set,0,60,false));
        Assert.Equal(1,ShowPlan.Advance(set,0,600,true));
        Assert.Equal(1,ShowPlan.Advance(set,1,600,true));
        Assert.Equal(2,ShowPlan.Advance(set,2,600,true));
        Assert.Equal(-1,ShowPlan.Advance([], -1,60,true));
    }
    [Fact]
    public void PauseConsumesNoRoundAndResumeCannotResetLimit()
    {
        var budget=new ShowBudget();
        Assert.False(budget.Admit(false));
        budget.Reset(2);
        Assert.True(budget.Admit(false));
        Assert.False(budget.Admit(true));
        Assert.True(budget.Admit(false));
        Assert.False(budget.Admit(false));
        Assert.False(budget.Admit(true));
        Assert.False(budget.Admit(false));
        budget.Reset(0);
        for(int i=0;i<100;i++)Assert.True(budget.Admit(false));
    }
    [Theory]
    [InlineData("Chọn kênh, hai!",ShowIntent.Select,2,false)]
    [InlineData("Khóa âm lượng kênh mười sáu.",ShowIntent.Lock,16,true)]
    [InlineData("TĂNG KÊNH 1",ShowIntent.Raise,1,true)]
    [InlineData("giảm micro ba",ShowIntent.Lower,3,true)]
    [InlineData("Dừng AI!",ShowIntent.Stop,0,false)]
    [InlineData("bài tiếp theo",ShowIntent.Next,0,true)]
    [InlineData("Bài trước.",ShowIntent.Previous,0,true)]
    [InlineData("vì sao lời hát không rõ",ShowIntent.Clarity,0,false)]
    [InlineData("làm gì khi có hú?",ShowIntent.Feedback,0,false)]
    [InlineData("đừng tăng kênh một",ShowIntent.Help,0,false)]
    [InlineData("tăng kênh 17",ShowIntent.Help,0,false)]
    [InlineData("tăng kênh 1, 5",ShowIntent.Help,0,false)]
    [InlineData("đừng dừng AI",ShowIntent.Help,0,false)]
    [InlineData("chuyển bài rồi tăng kênh 2",ShowIntent.Help,0,false)]
    [InlineData("Tròn kinh hai",ShowIntent.Help,0,false)]
    public void SpeechUsesWholeCommands(string text,ShowIntent kind,int channel,bool approval)
    {
        var result=ShowCommand.Parse(text);
        Assert.Equal(kind,result.Kind);Assert.Equal(channel,result.Channel);Assert.Equal(approval,result.Confirm);
    }
    [Fact]
    public void AdviceRequiresEvidenceAndPrioritizesPeaks()
    {
        string Ask(BandSource? input,int n)=>ShowCoach.Answer(ShowIntent.Clarity,input,n,null,"","");
        BandSource vocal=new(1,Instrument.Lead,-26,-14,4);
        Assert.Contains("Chưa đo",Ask(null,0));
        Assert.Contains("Chưa đủ",Ask(vocal,0));
        Assert.Contains("300 Hz",Ask(vocal,15));
        Assert.Contains("Gain",Ask(vocal with{Peak=-5},15));
    }
}
