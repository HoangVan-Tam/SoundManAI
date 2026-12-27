namespace AutoEQ.Application;

public record UsbDevice(uint Id, string Uid, string Name, double Rate, int Inputs, int Outputs)
{
    public override string ToString() => $"{Name}   •   {Inputs} vào / {Outputs} ra   •   {Rate:N0} Hz   •   Mã {Id}";
}

public record MeterReading(double[] Peaks, double Rms, uint Dropped, long Clips, long Invalid, Spectrum? Spectrum = null)
{
    public int Frames { get; init; }
}

public interface IAudioCapture
{
    UsbDevice[] Discover();
    Task MonitorAsync(UsbDevice device, int channel, ISpectrumAnalyzer analyzer, IProgress<MeterReading> progress, CancellationToken token);
}

public record SpectralPeak(double Hz, double Db);
public record Spectrum(double BinHz, double[] Db, SpectralPeak[] Peaks);
public interface ISpectrumAnalyzer
{
    void Add(ReadOnlySpan<float> frames, int stride, int offset);
    Spectrum? Snapshot();
}

public interface IMeasurementCapture
{
    Task<Domain.CapturePair> MeasureAsync(UsbDevice device, Domain.Routing route, float[] stimulus,
        IProgress<int> progress, CancellationToken token);
}
