using AutoEQ.Application;

namespace AutoEQ.Audio;

// One instance per input session. All durations use captured frames, independent of UI refresh.
public sealed class LiveMonitor
{
    public const int Rate = 48000;
    private static readonly int[] Edges = [20, 80, 250, 500, 2000, 6000, 20000];
    public static IReadOnlyList<string> Labels { get; } =
        ["20–80 Hz", "80–250 Hz", "250–500 Hz", "500 Hz–2 kHz", "2–6 kHz", "6–20 kHz"];
    private readonly double[] average = new double[6], sum = new double[6];
    private double[]? baseline;
    private readonly Queue<string> events = new();
    private long frames, collected, quiet, near, toneFrames, previousClips;
    private double candidate;
    private bool initialized;
    private Spectrum? last;
    private string lastWarning = "";
    public double Seconds => frames / (double)Rate;
    public double ReferenceSeconds => collected / (double)Rate;
    public bool Learning { get; private set; }
    public bool HasReference => baseline != null;
    public double? ToneHz { get; private set; }
    public double Highest { get; private set; } = -120;
    public string Warning { get; private set; } = "";
    public IEnumerable<string> History => events.Reverse();
    public double? Difference(int band) => baseline == null || !initialized || quiet > 0 ? null :
        10 * Math.Log10(Math.Max(1e-12, average[band]) / Math.Max(1e-12, baseline[band]));

    public void StartReference()
    {
        Learning = true;
        collected = 0;
        Array.Clear(sum);
    }

    public void ClearReference()
    {
        baseline = null;
        collected = 0;
        Learning = false;
    }

    public void Add(MeterReading reading, int channel)
    {
        int count = reading.Frames;
        if (count <= 0 || channel < 1 || channel > reading.Peaks.Length) throw new ArgumentOutOfRangeException();
        frames += count;
        double peak = reading.Peaks[channel-1];
        Highest = Math.Max(Highest, peak);
        bool clip = reading.Clips > previousClips || peak >= 0;
        previousClips = reading.Clips;
        bool error = reading.Invalid > 0 || reading.Dropped > 0 || !double.IsFinite(reading.Rms + peak);
        quiet = reading.Rms <= -80 ? quiet + count : 0;
        near = peak >= -3 ? near + count : 0;
        var spectrum = reading.Spectrum;
        if (error || quiet > 0 || clip || spectrum == null)
        {
            candidate = toneFrames = 0;
            ToneHz = null;
            if (error || clip || quiet >= Rate) initialized = false;
            if (Learning && (error || clip)) StartReference();
        }
        else
        {
            if (!ReferenceEquals(spectrum,last))
            {
                last = spectrum;
                MeasureBands(spectrum);
                double hz = NarrowPeak(spectrum);
                if (hz == 0 || Math.Abs(hz-candidate) > Math.Max(spectrum.BinHz, candidate*.005))
                {
                    candidate = hz;
                    toneFrames = 0;
                }
            }
            if (candidate > 0) toneFrames += count;
            ToneHz = toneFrames >= Rate * 1.5 ? candidate : null;
            if (Learning && initialized)
            {
                for (int i=0; i<6; i++) sum[i] += current[i] * count;
                collected += count;
                if (collected >= 10*Rate)
                {
                    baseline = sum.Select(v => v / collected).ToArray();
                    Learning = false;
                    Log("Đã lưu mốc thử âm");
                }
            }
        }
        string key = error ? "error" : clip ? "clip" : near >= Rate/4 ? "near" :
            quiet >= Rate*2 ? "quiet" : ToneHz != null ? "tone" : "";
        Warning = key switch
        {
            "error" => "Dữ liệu USB lỗi • dừng và kiểm tra lại",
            "clip" => "Chạm toàn thang • kiểm tra độ lợi đầu vào",
            "near" => "Đỉnh gần 0 dBFS • ít khoảng dự phòng",
            "quiet" => "Tín hiệu rất nhỏ • kiểm tra mic và cổng USB",
            "tone" => $"Đỉnh hẹp kéo dài {ToneHz:F0} Hz • có thể hú hoặc là nốt nhạc",
            _ => ""
        };
        if (key != "" && key != lastWarning) Log(Warning);
        lastWarning = key;
    }

    private void Log(string text)
    {
        events.Enqueue($"{TimeSpan.FromSeconds(Seconds):hh\\:mm\\:ss}   {text}");
        if (events.Count > 6) events.Dequeue();
    }

    private readonly double[] current = new double[6];
    private void MeasureBands(Spectrum s)
    {
        Array.Clear(current);
        int band=0;
        for (int i=(int)Math.Ceiling(20/s.BinHz); i<s.Db.Length && i*s.BinHz<20000; i++)
        {
            while (i*s.BinHz >= Edges[band+1]) band++;
            current[band] += Math.Pow(10,s.Db[i]/10);
        }
        double total = current.Sum();
        if (!double.IsFinite(total) || total <= 1e-11) { initialized=false; return; }
        for (int i=0;i<6;i++)
        {
            current[i] /= total;
            average[i] = initialized ? .92*average[i]+.08*current[i] : current[i];
        }
        initialized = true;
    }

    // Compare the peak with nearby bins outside the main lobe of the Hann window.
    private static double NarrowPeak(Spectrum s)
    {
        foreach (var peak in s.Peaks)
        {
            if (peak.Hz < 100 || peak.Hz > 12000 || peak.Db < -45) continue;
            int center=(int)Math.Round(peak.Hz/s.BinHz);
            if (center<10 || center+10>=s.Db.Length) continue;
            double floor=0;
            for (int j=3;j<=10;j++) floor+=s.Db[center-j]+s.Db[center+j];
            if (peak.Db - floor/16 >= 15) return peak.Hz;
        }
        return 0;
    }
}
