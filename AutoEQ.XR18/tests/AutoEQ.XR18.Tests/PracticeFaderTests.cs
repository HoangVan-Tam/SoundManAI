using Xunit;
namespace AutoEQ.XR18.Tests;

public class PracticeFaderTests
{
    [Fact]
    public void MovingOneStripOnlyChangesItsSimulatedLevel()
    {
        using var desk=new BandDesk(null,"");
        Assert.Equal(.5f,desk.ConsoleFader(1));
        Assert.True(desk.SetPracticeFader(16,BandLevels.Raw(-20)));
        Assert.Equal(-20,BandLevels.Db(desk.ConsoleFader(16)!.Value),3);
        Assert.Equal(.5f,desk.ConsoleFader(1));
        Assert.False(desk.Pending);
        Assert.False(desk.Ready);
    }

    [Fact]
    public void RejectsInvalidChannelAndUnsafeLevel()
    {
        using var desk=new BandDesk(null,"");
        Assert.False(desk.SetPracticeFader(17,.5f));
        Assert.False(desk.SetPracticeFader(0,.5f));
        foreach(float raw in new[]{float.NaN,1f,0f,BandLevels.Raw(-46)})
            Assert.False(desk.SetPracticeFader(1,raw));
        Assert.Equal(.5f,desk.ConsoleFader(1));
    }
}
