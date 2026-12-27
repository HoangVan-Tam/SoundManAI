using System.Globalization;
using System.Numerics;
using AutoEQ.Domain;
using MathNet.Numerics.IntegralTransforms;

namespace AutoEQ.DSP;

public static class MeasurementDsp
{
    public const int Rate = 48000, Size = 16384;
    // One second of ambient capture, one second fade-in, eight steady seconds, one second fade-out.
    public static float[] PinkNoise(int seed, double peakDb = -42)
    {
        if (!double.IsFinite(peakDb) || peakDb is < -60 or > -30) throw new ArgumentOutOfRangeException(nameof(peakDb));
        var rng = new Random(seed);
        var bins = new Complex[524288];
        for (int k = 1; k < bins.Length/2; k++)
        {
            double hz = k * (double)Rate / bins.Length;
            if (hz is < 20 or > 20000) continue;
            bins[k] = Complex.FromPolarCoordinates(1 / Math.Sqrt(hz), rng.NextDouble()*2*Math.PI);
            bins[^k] = Complex.Conjugate(bins[k]);
        }
        Fourier.Inverse(bins, FourierOptions.AsymmetricScaling);
        var signal = new float[11*Rate];
        double scale = Math.Pow(10,peakDb/20) / bins.Max(x => Math.Abs(x.Real));
        for (int i = Rate; i < signal.Length; i++)
        {
            double t = Math.Min(1, Math.Min(i-Rate,signal.Length-1-i)/(double)Rate);
            signal[i] = (float)(bins[i-Rate].Real * scale * (.5-.5*Math.Cos(Math.PI*t)));
        }
        return signal;
    }

    public static CalibrationPoint[] Parse(IEnumerable<string> lines, bool measuredResponse)
    {
        var points = new List<CalibrationPoint>();
        foreach (string raw in lines)
        {
            var s = raw.Trim();
            if (s.Length == 0 || "#;*".Contains(s[0])) continue;
            var fields = s.Split([' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 2 ||
                !double.TryParse(fields[0],NumberStyles.Float,CultureInfo.InvariantCulture,out double hz) ||
                !double.TryParse(fields[1],NumberStyles.Float,CultureInfo.InvariantCulture,out double db) ||
                !double.IsFinite(hz) || !double.IsFinite(db) || hz <= 0 ||
                (points.Count > 0 && hz <= points[^1].Hz))
                throw new FormatException("Cần các cặp Hz và dB theo tần số tăng dần. Kiểm tra định dạng tệp hiệu chuẩn.");
            points.Add(new(hz, measuredResponse ? -db : db));
        }
        if (points.Count < 2) throw new FormatException("Cần ít nhất hai điểm hiệu chuẩn.");
        return points.ToArray();
    }

    public static double Correction(CalibrationPoint[] points, double hz)
    {
        if (points.Length == 0) return 0;
        if (hz < points[0].Hz || hz > points[^1].Hz) return double.NaN;
        int lo = 0, hi = points.Length-1;
        while (hi-lo > 1)
        {
            int mid = (lo+hi)/2;
            if (points[mid].Hz <= hz) lo = mid;
            else hi = mid;
        }
        var a = points[lo];
        var b = points[hi];
        return a.CorrectionDb + (b.CorrectionDb-a.CorrectionDb)*Math.Log(hz/a.Hz)/Math.Log(b.Hz/a.Hz);
    }

    // A dry digital tap should reproduce the outgoing sequence with stable gain and lag.
    // Validate twice without moving either input relative to the other.
    public static void VerifyReference(float[] stimulus, float[] reference)
    {
        if (stimulus.Length != 11*Rate || reference.Length != stimulus.Length)
            throw new IOException("Tín hiệu tham chiếu chưa đủ.");
        int Lag(int start)
        {
            const int length = 32768, margin = 16384;
            var source = new Complex[65536];
            var tap = new Complex[65536];
            double energy = 0;
            for (int i=0; i<length; i++)
            {
                double v = stimulus[start+i];
                source[i] = v;
                energy += v*v;
            }
            for (int i=0; i<tap.Length; i++) tap[i] = reference[start-margin+i];
            Fourier.Forward(source, FourierOptions.AsymmetricScaling);
            Fourier.Forward(tap, FourierOptions.AsymmetricScaling);
            for (int i=0; i<tap.Length; i++) tap[i] *= Complex.Conjugate(source[i]);
            Fourier.Inverse(tap, FourierOptions.AsymmetricScaling);
            int best = 0;
            for (int i=1; i<=2*margin; i++)
                if (tap[i].Real > tap[best].Real) best = i;
            double received = 0;
            for (int i=0; i<length; i++)
            {
                double v = reference[start-margin+best+i];
                received += v*v;
            }
            if (!(tap[best].Real > .9*Math.Sqrt(energy*received)))
                throw new IOException("Tham chiếu không khớp nhiễu hồng. Dùng tín hiệu USB trực tiếp, không đảo cực.");
            return best-margin;
        }
        if (Lag(3*Rate) != Lag(8*Rate)) throw new IOException("Thời điểm tham chiếu thay đổi trong khi thu.");
    }

    public static Response Analyze(CapturePair pair, CalibrationPoint[] calibration, CancellationToken token = default)
    {
        if (pair.Reference.Length != 11*Rate || pair.Mic.Length != pair.Reference.Length)
            throw new ArgumentException("Chưa thu đủ hai tín hiệu.");
        const int count = Size/2+1;
        var xx = new double[count];
        var yy = new double[count];
        var noise = new double[count];
        var quietRef = new double[count];
        var yx = new Complex[count];
        var x = new Complex[Size];
        var y = new Complex[Size];
        var window = Enumerable.Range(0,Size).Select(i => .5-.5*Math.Cos(2*Math.PI*i/Size)).ToArray();
        double ambient = 0;
        for (int i=0; i<pair.Mic.Length; i++)
        {
            double mic = pair.Mic[i], reference = pair.Reference[i];
            if (!double.IsFinite(mic) || !double.IsFinite(reference) || Math.Max(Math.Abs(mic),Math.Abs(reference)) >= .98)
                throw new IOException("Quá tải hoặc mẫu lỗi. Kiểm tra độ lợi.");
            if (i < Rate) ambient += mic*mic;
        }
        int Accumulate(int first, int end, bool quiet)
        {
            int windows = 0;
            for (int start=first; start+Size<=end; start+=Size/2)
            {
                token.ThrowIfCancellationRequested();
                for (int i=0;i<Size;i++)
                {
                    x[i] = pair.Reference[start+i]*window[i];
                    y[i] = pair.Mic[start+i]*window[i];
                }
                Fourier.Forward(x, FourierOptions.NoScaling);
                Fourier.Forward(y, FourierOptions.NoScaling);
                for (int k=0;k<count;k++)
                {
                    (quiet ? quietRef : xx)[k] += x[k].Magnitude*x[k].Magnitude;
                    (quiet ? noise : yy)[k] += y[k].Magnitude*y[k].Magnitude;
                    if (!quiet) yx[k] += y[k]*Complex.Conjugate(x[k]);
                }
                windows++;
            }
            return windows;
        }
        int baseline = Accumulate(0,Rate,true);
        int frames = Accumulate(2*Rate+Rate/4,10*Rate,false);
        var result = new List<ResponseBin>();
        for (int k=1;k<count;k++)
        {
            double hz = k*(double)Rate/Size;
            if (hz is < 20 or > 20000) continue;
            double refPower = xx[k]/frames;
            double snr = 10*Math.Log10(Math.Max(1e-20, yy[k]/frames)/Math.Max(1e-20,noise[k]/baseline));
            double coherence = Math.Clamp(yx[k].Magnitude*yx[k].Magnitude / Math.Max(1e-40,xx[k]*yy[k]),0,1);
            Complex h = yx[k]/Math.Max(1e-20,xx[k]);
            double correction = Correction(calibration,hz);
            bool valid = refPower > Math.Max(1e-5,10*quietRef[k]/baseline) && snr >= 10 &&
                coherence >= .8 && double.IsFinite(correction);
            result.Add(new(hz,20*Math.Log10(Math.Max(1e-12,h.Magnitude))+correction,
                           h.Phase*180/Math.PI,coherence,snr,valid));
        }
        return new(result.ToArray(),frames,10*Math.Log10(Math.Max(1e-14,ambient/Rate)));
    }
}
