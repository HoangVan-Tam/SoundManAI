using AutoEQ.Domain;
using Xunit;
namespace AutoEQ.Audio.Tests;
public class YamnetTests
{
    [Fact]
    public void ModelRunsOnSilence()
    {
        using var model=new YamnetModel();
        Assert.Equal(Instrument.Unknown,model.Predict(new float[96000]).Kind);
    }
    [Fact]
    public void WeakOrAmbiguousClassAbstains()
    {
        var output=new float[521];
        output[137]=.18f;
        Assert.Equal(Instrument.Unknown,YamnetModel.Decode(output).Kind);
        output[137]=.65f;
        Assert.Equal(Instrument.Bass,YamnetModel.Decode(output).Kind);
        output[24]=.64f;
        Assert.Equal(Instrument.Unknown,YamnetModel.Decode(output).Kind);
    }
}
