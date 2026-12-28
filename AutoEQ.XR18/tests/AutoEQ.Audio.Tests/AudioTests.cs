using AutoEQ.Application;
using Xunit;

namespace AutoEQ.Audio.Tests;

public class AudioTests
{
    [Fact]
    public void NativeDeviceEnumeration()
    {
        if (!OperatingSystem.IsMacOS() && !OperatingSystem.IsWindows())
        {
            var error = Assert.Throws<IOException>(() => new CoreAudioCapture().Discover());
            Assert.Equal(CoreAudioCapture.UnsupportedMessage, error.Message);
            return;
        }
        var inputs = new CoreAudioCapture().Discover();
        Console.WriteLine($"CoreAudio returned {inputs.Length} USB inputs");
        Assert.All(inputs, d => Assert.True(d.Inputs > 0));
    }

    private static readonly UsbDevice Desk = new(1, "uid", "X-AIR XR18", 48000, 18, 18);

    [Fact]
    public void RequireNativeFormat()
    {
        Assert.True(CoreAudioCapture.IsXr18(Desk));
        CoreAudioCapture.Check(Desk);
        Assert.Throws<IOException>(() => CoreAudioCapture.Check(Desk with { Rate = 44100 }));
        Assert.Throws<IOException>(() => CoreAudioCapture.Check(Desk with { Inputs = 2 }));
        Assert.Throws<IOException>(() => CoreAudioCapture.Check(Desk with { Outputs = 2 }));
        Assert.Throws<IOException>(() => CoreAudioCapture.Check(Desk with { Uid = "" }));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(16)]
    [InlineData(18)]
    public void InterleavedMapping(int channel)
    {
        var meter = new LevelMeter(channel);
        var block = new float[4800*18];
        for (int i=0; i<4800; i++)
        {
            block[i*18 + channel%18] = 1;
            block[i*18 + channel-1] = (float)(.5*Math.Sin(2*Math.PI*i/48));
        }
        meter.Add(block.AsSpan(0,18*7));
        meter.Add(block.AsSpan(18*7));
        var reading = meter.Finish(0);
        Assert.Equal(-9.0309, reading.Rms, 4);
        Assert.Equal(-6.0206, reading.Peaks[channel-1], 4);
        Assert.Equal(0, reading.Peaks[channel%18]);
        Assert.Equal(0, reading.Clips);
        Assert.Equal("Có tín hiệu", LevelMeter.Validate(reading, channel));
        Assert.Equal(0, meter.Frames);
    }

    [Fact]
    public void LatchFaultsAndResetLevels()
    {
        var meter = new LevelMeter(16);
        var frame = new float[18];
        meter.Add(frame);
        Assert.StartsWith("Tín hiệu rất nhỏ", LevelMeter.Validate(meter.Finish(0),16));
        frame[15] = -.9f;
        meter.Add(frame);
        Assert.StartsWith("Ít khoảng dự phòng", LevelMeter.Validate(meter.Finish(0),16));
        meter.Add(frame);
        Assert.StartsWith("Mất âm thanh", LevelMeter.Validate(meter.Finish(1),16));
        frame[15] = -1;
        meter.Add(frame);
        Assert.Equal(1,meter.Finish(1).Clips);
        frame[15] = float.NaN;
        meter.Add(frame);
        var bad = meter.Finish(1);
        Assert.Equal(1,bad.Invalid);
        Assert.Equal(1,bad.Clips);
        Assert.Equal(-120,bad.Peaks[15]);
        Assert.StartsWith("Mẫu PCM không hợp lệ", LevelMeter.Validate(bad,16));
    }

    [Fact]
    public void RejectMalformedInput()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new LevelMeter(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LevelMeter(19));
        Assert.Throws<ArgumentException>(() => new LevelMeter(16).Add(new float[17]));
    }
}
