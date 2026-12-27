using System.Numerics;
using AutoEQ.Application;
using MathNet.Numerics.IntegralTransforms;

namespace AutoEQ.Audio;

public sealed class SpectrumAnalyzer : ISpectrumAnalyzer
{
    public const int Rate = 48000;
    private readonly int n;
    private readonly double weight, ratio;
    private readonly double[] window, buffer, power, prefix;
    private readonly Complex[] fft;
    private int filled;
    private bool initialized, dirty;
    private Spectrum? last;

    public SpectrumAnalyzer(int size = 8192, double seconds = .5, int fraction = 12)
    {
        if (size is < 1024 or > 32768 || !int.IsPow2(size)) throw new ArgumentOutOfRangeException(nameof(size));
        if (!double.IsFinite(seconds) || seconds is < 0 or > 10) throw new ArgumentOutOfRangeException(nameof(seconds));
        if (fraction is not (0 or 3 or 12)) throw new ArgumentOutOfRangeException(nameof(fraction));
        n = size;
        weight = seconds == 0 ? 1 : 1 - Math.Exp(-n / (2.0 * Rate * seconds));
        ratio = fraction == 0 ? 1 : Math.Pow(2, .5 / fraction);
        buffer = new double[n];
        fft = new Complex[n];
        power = new double[n / 2 + 1];
        prefix = new double[power.Length + 1];
        window = new double[n];
        for (int i = 0; i < n; i++) window[i] = .5 - .5 * Math.Cos(2 * Math.PI * i / n);
    }

    public void Add(ReadOnlySpan<float> frames, int stride = 1, int offset = 0)
    {
        if (stride <= 0 || offset < 0 || offset >= stride || frames.Length % stride != 0)
            throw new ArgumentException("Cấu trúc khung xen kẽ không hợp lệ");
        for (int i = offset; i < frames.Length; i += stride)
        {
            if (!float.IsFinite(frames[i])) throw new IOException("Mẫu phân tích không hợp lệ. Hãy thu lại.");
            buffer[filled++] = frames[i];
            if (filled != n) continue;
            for (int j = 0; j < n; j++) fft[j] = new Complex(buffer[j] * window[j], 0);
            Fourier.Forward(fft, FourierOptions.NoScaling);
            for (int k = 0; k < power.Length; k++)
            {
                // Periodic Hann sum = N/2. Double only bins with a negative-frequency partner.
                double amplitude = fft[k].Magnitude * (k == 0 || k == n/2 ? 2 : 4) / n;
                double p = amplitude * amplitude;
                power[k] = initialized ? (1 - weight) * power[k] + weight * p : p;
            }
            initialized = dirty = true;
            filled = n / 2;
            Array.Copy(buffer, filled, buffer, 0, filled);
        }
    }

    private static double Db(double p) => 10 * Math.Log10(Math.Max(1e-14, p));

    public Spectrum? Snapshot()
    {
        if (!dirty) return last;
        double step = (double)Rate / n;
        var levels = new double[power.Length];
        for (int k = 0; k < power.Length; k++) prefix[k+1] = prefix[k] + power[k];
        var peaks = new List<SpectralPeak>();
        for (int k = 0; k < power.Length; k++)
        {
            int lo = (int)Math.Ceiling(k / ratio);
            int hi = Math.Min(power.Length - 1, (int)Math.Floor(k * ratio));
            levels[k] = Db(lo == hi ? power[k] : (prefix[hi+1] - prefix[lo]) / (hi-lo+1));
            if (k == 0 || k == power.Length-1 || power[k] < 1e-10 ||
                power[k] <= power[k-1] || power[k] < power[k+1]) continue;
            // Parabolic interpolation in log magnitude on the unsmoothed average.
            double a = Db(power[k-1]), b = Db(power[k]), c = Db(power[k+1]);
            double delta = Math.Clamp(.5 * (a-c) / (a-2*b+c), -.5, .5);
            double hz = (k + delta) * step;
            if (hz is < 20 or > 20000) continue;
            var peak = new SpectralPeak(hz, b - .25 * (a-c) * delta);
            int at = peaks.FindIndex(x => x.Db < peak.Db);
            peaks.Insert(at < 0 ? peaks.Count : at, peak);
            if (peaks.Count > 3) peaks.RemoveAt(3);
        }
        dirty = false;
        return last = new(step, levels, peaks.ToArray());
    }
}
