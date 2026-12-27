using AutoEQ.Application;
using AutoEQ.Domain;
using AutoEQ.XR18;
using System.Text.Json;

namespace AutoEQ.Calibration;

public sealed class DiagnosticLog(string directory)
{
    private readonly string name=$"commission-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.jsonl";
    public string FilePath=>Path.Combine(directory,name);
    public void Record(string check,string outcome,object evidence)
    {
        Directory.CreateDirectory(directory);
        var row=new {Utc=DateTimeOffset.UtcNow,Check=check,Outcome=outcome,Evidence=evidence};
        File.AppendAllText(FilePath,JsonSerializer.Serialize(row)+Environment.NewLine);
    }
}

public record InputSample(UsbDevice Device,double[] Rms,double[] Peak,int Frames);
public record ChannelResult(int Expected,int Detected,double Rise,double Separation,string Outcome);

// Consume input blocks on the monitor worker. No playback interface is needed.
public sealed class InputProbe : ISpectrumAnalyzer
{
    private const int Length=48000*3;
    private readonly double[] energy=new double[18], peak=new double[18];
    private int frames;
    public Spectrum? Snapshot()=>null;
    public void Add(ReadOnlySpan<float> data,int stride,int offset)
    {
        if(stride!=18 || data.Length%18!=0) throw new IOException("Cần khung âm thanh đủ 18 kênh.");
        for(int i=0;i<data.Length && frames<Length;i+=18,frames++)
        for(int ch=0;ch<18;ch++)
        {
            double value=data[i+ch];
            if (!double.IsFinite(value)) throw new IOException("Mẫu PCM không hợp lệ.");
            peak[ch]=Math.Max(peak[ch],Math.Abs(value));
            energy[ch]+=value*value;
        }
    }

    private sealed class Monitor(Action<MeterReading> check):IProgress<MeterReading>
    {
        public void Report(MeterReading reading)=>check(reading);
    }

    public static async Task<InputSample> Capture(IAudioCapture audio,UsbDevice device,CancellationToken token)
    {
        if (device.Inputs!=18 || device.Outputs!=18 || device.Rate!=48000 || string.IsNullOrEmpty(device.Uid))
            throw new IOException("Chọn XR18 18×18 ở 48 kHz.");
        var probe=new InputProbe();
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(token);
        stop.CancelAfter(TimeSpan.FromSeconds(30));
        var progress=new Monitor(r=>
        {
            if(r.Invalid!=0 || r.Dropped!=0) throw new IOException("Âm thanh lỗi hoặc mất khối dữ liệu.");
            if(probe.frames==Length) stop.Cancel();
        });
        try { await audio.MonitorAsync(device,16,probe,progress,stop.Token); }
        catch(OperationCanceledException) when (!token.IsCancellationRequested && stop.IsCancellationRequested) { }
        token.ThrowIfCancellationRequested();
        if (probe.frames!=Length) throw new IOException("Thu chưa đủ. Kiểm tra USB và quyền mic.");
        static double Db(double a)=>20*Math.Log10(Math.Max(1e-6,a));
        return new(device,probe.energy.Select(e=>Db(Math.Sqrt(e/Length))).ToArray(),probe.peak.Select(Db).ToArray(),probe.frames);
    }

    public static ChannelResult Compare(InputSample quiet,InputSample signal,int expected)
    {
        if(quiet.Device!=signal.Device || expected is <1 or >18) throw new ArgumentException("Lặp lại cả hai lần kiểm tra trên cùng thiết bị.");
        var order=Enumerable.Range(0,18).OrderByDescending(i=>signal.Rms[i]).ToArray();
        int best=order[0];
        double rise=signal.Rms[best]-quiet.Rms[best];
        double separation=signal.Rms[best]-signal.Rms[order[1]];
        string outcome=signal.Peak.Concat(quiet.Peak).Max()>=-3?"Ít khoảng dự phòng • giảm độ lợi rồi thử lại":
            signal.Rms[best]<-70 || rise<12?"Mức tăng quá nhỏ • thử lại với nguồn đã cách ly":
            separation<10?"Chưa rõ nguồn • kiểm tra đường gửi trùng và các ngõ vào khác":
            best+1!=expected?"Sai ánh xạ cổng":"Đã xác nhận tín hiệu riêng";
        return new(expected,best+1,rise,separation,outcome);
    }
}

public sealed record CheckPoint(int Band,Peq Requested,EqReview Plan);
public sealed record CheckResult(int Band,EqState Before,EqState Applied,EqState Restored);
public sealed class DeskProbe(EqController controller,SpeakerPath output)
{
    public static bool Matches(Peq observed,Peq read) =>
        observed.Hz is >=20 and <=20000 && observed.Gain is >=-15 and <=15 && observed.Q is >=.3 and <=10 &&
        Math.Abs(Math.Log(observed.Hz/read.Hz))<=.025 && Math.Abs(observed.Gain-read.Gain)<=.11 &&
        Math.Abs(observed.Q-read.Q)<=Math.Max(.055,read.Q*.04);

    public async Task<EqState> ReadStable(CancellationToken token)
    {
        var a=await controller.ReadAsync(token);
        var b=await controller.ReadAsync(token);
        if (!a.Same(b)) throw new IOException("EQ thay đổi giữa hai lượt đọc. Dừng chỉnh sửa ở nơi khác rồi thử lại.");
        return b;
    }

    public bool Pending=>controller.RecoveryNeeded;
    public async Task<CheckPoint> Review(EqState baseline,int point,CancellationToken token)
    {
        Peq f=point switch {1=>new(200,-1,1),2=>new(2000,-2,4),_=>throw new ArgumentException("Điểm thử không hợp lệ.")};
        if (baseline.Values["on"]!=1 || baseline.Values["mode"]!=0 ||
            baseline.Values.GetValueOrDefault(EqProtocol.Link)!=0)
            throw new IOException("Cần bật PEQ và tách liên kết Bus 1. Ứng dụng không đổi chế độ hoặc liên kết.");
        int slot=Enumerable.Range(1,6).FirstOrDefault(i=>baseline.Type(i)==2 && baseline.Flat(i));
        if (slot==0) throw new IOException("Không có dải PEQ phẳng. Các bộ lọc hiện tại được giữ nguyên.");
        var original=await controller.SnapshotAsync(token);
        if (!baseline.Same(original)) throw new IOException("EQ đã thay đổi sau khi đối chiếu. Đọc lại.");
        var plan=await controller.PrepareAsync(EqAction.Apply,[f],new(output,20,20000,new(),1,2,0),token);
        if(!plan.Before.Same(baseline) || plan.Target.Values.Any(k=>
            k.Value!=baseline.Values[k.Key] && !new[]{$"{slot}/f",$"{slot}/g",$"{slot}/q"}.Contains(k.Key)))
            throw new IOException("Có thay đổi ngoài dải PEQ đã chọn.");
        return new(slot,f,plan);
    }

    public async Task<CheckResult> Trial(CheckPoint point,bool approved,Func<CancellationToken,Task> observe,
        CancellationToken stop,CancellationToken connection)
    {
        using var operation=CancellationTokenSource.CreateLinkedTokenSource(stop,connection);
        var applied=await controller.CommitAsync(point.Plan,approved,operation.Token);
        // Consent includes the matching undo. Never try a rollback on a reconnected or changed desk.
        using var interval=CancellationTokenSource.CreateLinkedTokenSource(operation.Token);
        interval.CancelAfter(TimeSpan.FromSeconds(20));
        EqState restored;
        try { await observe(interval.Token).WaitAsync(interval.Token); }
        catch(OperationCanceledException) when (interval.IsCancellationRequested) { }
        finally
        {
            using var limit=CancellationTokenSource.CreateLinkedTokenSource(connection);
            limit.CancelAfter(TimeSpan.FromSeconds(25));
            var undo=await controller.PrepareAsync(EqAction.Undo,[],null,limit.Token);
            if(!undo.Before.Same(applied) || !undo.Target.Same(point.Plan.Before))
                throw new IOException("Hoàn tác không còn khớp phép thử. Giữ loa tắt tiếng và kiểm tra EQ XR18.");
            restored=await controller.CommitAsync(undo,true,limit.Token);
            if (!restored.Same(point.Plan.Before) || !(await ReadStable(limit.Token)).Same(restored))
                throw new IOException("Không thể xác minh độc lập EQ gốc.");
        }
        return new(point.Band,point.Plan.Before,applied,restored);
    }
}
