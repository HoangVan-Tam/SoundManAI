using AutoEQ.Application;

namespace AutoEQ.Audio;

public sealed class LevelMeter
{
    public const int Channels = 18;
    private readonly int index;
    private readonly double[] peaks = new double[Channels];
    private double energy;
    private long clips, invalid;
    public int Frames { get; private set; }

    public LevelMeter(int channel)
    {
        if (channel is < 1 or > Channels) throw new ArgumentOutOfRangeException(nameof(channel));
        index = channel - 1;
    }

    public void Add(ReadOnlySpan<float> interleaved)
    {
        if (interleaved.Length % Channels != 0) throw new ArgumentException("Khung USB không đầy đủ");
        for (int i = 0; i < interleaved.Length; i += Channels)
        {
            for (int ch = 0; ch < Channels; ch++)
            {
                double value = interleaved[i + ch];
                if (!double.IsFinite(value)) { invalid++; continue; }
                peaks[ch] = Math.Max(peaks[ch], Math.Abs(value));
                if (ch != index) continue;
                if (Math.Abs(value) >= 1) clips++;
                energy += value * value;
            }
            Frames++;
        }
    }

    private static double Db(double amplitude) => 20 * Math.Log10(Math.Max(1e-6, amplitude));

    public MeterReading Finish(uint dropped)
    {
        if (Frames == 0) throw new InvalidOperationException("Không có dữ liệu đo");
        var reading = new MeterReading(Array.ConvertAll(peaks, Db), Db(Math.Sqrt(energy / Frames)),
                                       dropped, clips, invalid) { Frames = this.Frames };
        Frames = 0;
        energy = 0;
        Array.Clear(peaks);
        return reading;
    }

    public static string Validate(MeterReading reading, int channel) => reading switch
    {
        { Invalid: > 0 } => "Mẫu PCM không hợp lệ • hãy thu lại",
        { Clips: > 0 } => "Chạm mức tối đa • kiểm tra độ lợi và thu lại",
        { Dropped: > 0 } => "Mất âm thanh • hãy thu lại",
        _ when reading.Peaks[channel-1] >= -3 => "Ít khoảng dự phòng",
        { Rms: <= -80 } => "Tín hiệu rất nhỏ • kiểm tra ngõ vào và định tuyến",
        _ => "Có tín hiệu"
    };
}
