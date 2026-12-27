using Xunit;
namespace AutoEQ.Audio.Tests;

public class MicCheckTests
{
    [Theory]
    [InlineData(-24,-42,0,"Phù hợp")]
    [InlineData(-40,-22,1,"Nghi nhầm")]
    [InlineData(-24,-26,0,"Nhiều cổng")]
    [InlineData(-60,-63,0,"Chưa đủ")]
    public void ChecksExpectedChannel(double a,double b,int winner,string message)
    {
        var test=new MicCheck(2,0);
        for(int i=0;i<80;i++)test.Add(i<20?[-70,-70]:[a,b]);
        var r=test.Finish();
        Assert.Equal(winner,r.Strongest);
        Assert.StartsWith(message,r.Result);
    }

    [Fact]
    public void RejectsInvalidAndIgnoresSingleTap()
    {
        var test=new MicCheck(2,0);
        Assert.Throws<IOException>(()=>test.Finish());
        Assert.Throws<IOException>(()=>test.Add([-3,-30]));
        Assert.Throws<IOException>(()=>test.Add([-60,double.NaN]));
        for(int i=0;i<80;i++)test.Add([i==40?-8:-65,-68]);
        Assert.StartsWith("Chưa đủ",test.Finish().Result);
    }
}
