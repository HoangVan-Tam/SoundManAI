using AutoEQ.Domain;

namespace AutoEQ.Application;

public record AlignmentCapture(UsbDevice Device, Routing Route, int Peak, CalibrationPoint[] Curve,
    double ReferenceDb, Response Trace);

public sealed class AlignmentSet
{
    private readonly Dictionary<SpeakerPath,AlignmentCapture> runs = new();
    public void Clear() => runs.Clear();
    public void Add(AlignmentCapture capture)
    {
        capture.Route.Validate();
        if (capture.Route.Path!=SpeakerPath.Combined) runs.Remove(SpeakerPath.Combined);
        runs[capture.Route.Path]=capture;
    }

    public (Response Main,Response Sub,Response Combined) Get()
    {
        if (!runs.TryGetValue(SpeakerPath.MainLR,out var m) ||
            !runs.TryGetValue(SpeakerPath.SubBus1,out var s) ||
            !runs.TryGetValue(SpeakerPath.Combined,out var c))
            throw new ArgumentException("Đo riêng loa chính, loa siêu trầm rồi đo cả hai. Giữ cố định ngõ tham chiếu ra.");
        if (c.Route.DryOutput==0 || m.Route.Output!=c.Route.Output || s.Route.Output!=c.Route.SecondOutput)
            throw new ArgumentException("Giữ nguyên cổng loa chính, loa siêu trầm và tham chiếu riêng trong cả ba lần đo.");
        foreach (var run in runs.Values)
        {
            if (run.Device!=c.Device || run.Route.DryOutput!=c.Route.DryOutput || run.Route.Mic!=c.Route.Mic ||
                run.Route.Reference!=c.Route.Reference || run.Peak!=c.Peak || !run.Curve.SequenceEqual(c.Curve))
                throw new ArgumentException("Cả ba lần đo phải dùng cùng thiết bị, mic, tham chiếu, ngõ tham chiếu ra, mức đỉnh và hiệu chuẩn.");
            if (!double.IsFinite(run.ReferenceDb) || Math.Abs(run.ReferenceDb-c.ReferenceDb)>.25)
                throw new ArgumentException("Mức tham chiếu thay đổi. Kiểm tra điểm lấy tín hiệu riêng rồi đo lại.");
        }
        return (m.Trace,s.Trace,c.Trace);
    }
}
