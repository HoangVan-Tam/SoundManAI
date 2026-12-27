using AutoEQ.Application;
using AutoEQ.Domain;
using AutoEQ.DSP;
using AutoEQ.XR18;

namespace AutoEQ.Calibration;

public enum Operation { Apply, Recall, Original }
public sealed record Plan(int Index,EqController Controller,EqReview Review);
public sealed record Review(Guid Session,int Revision,Operation Action,List<Plan> Plans);

public sealed class CalibrationWorkflow(ProfileStore store, IMeasurementCapture audio,
    Func<Mixer,SpeakerPath,EqController> controller)
{
    private static readonly SpeakerPath[] Order=[SpeakerPath.MainLR,SpeakerPath.SubBus1,SpeakerPath.Combined];
    private Review? pending;

    public async Task<Profile> Begin(string name,Mixer device,Setup setup,CancellationToken token)
    {
        pending=null;
        setup.Validate();
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Nhập tên hồ sơ.");
        _=Resolve(setup.Device);
        var snapshots=new EqState[2];
        for(int i=0;i<2;i++)
            snapshots[i]=await controller(device,Order[i]).SnapshotAsync(token);
        token.ThrowIfCancellationRequested();
        var profile=new Profile(Guid.NewGuid(),name.Trim(),DateTimeOffset.UtcNow,device,setup,snapshots);
        store.Save(profile);
        return profile;
    }

    private UsbDevice Resolve(UsbDevice saved)
    {
        if (audio is not IAudioCapture devices) return saved;
        var matches=devices.Discover().Where(d=>d.Uid==saved.Uid).ToArray();
        if (matches.Length!=1 || matches[0] with {Id=saved.Id} != saved)
            throw new IOException("Kết nối lại đúng XR18 USB 48 kHz với cấu hình kênh ban đầu.");
        return matches[0];
    }

    private async Task CheckLive(Profile p,CancellationToken token)
    {
        for(int i=0;i<2;i++)
        {
            var desk=controller(p.Desk,Order[i]);
            var live=await desk.ReadAsync(token);
            if (desk.RecoveryNeeded || !live.Same(p.Expected(i)))
                throw new IOException($"{Order[i].Vi()} khác trạng thái đã lưu hoặc còn lệnh ghi dở. Phục hồi trong EQ XR18 trước khi tiếp tục.");
        }
    }

    private static void ValidateCapture(Profile p,AlignmentCapture run,int index,bool after)
    {
        if (run.Trace.Bins.Count(b=>b.Valid)<3 || !double.IsFinite(run.ReferenceDb))
            throw new IOException("Không đủ dữ liệu tin cậy. Kiểm tra tham chiếu, độ lợi mic và cách ly tín hiệu.");
        if (p.Before.Count>0 && Math.Abs(p.Before[0].ReferenceDb-run.ReferenceDb)>.25 ||
            after && Math.Abs(p.Before[index].ReferenceDb-run.ReferenceDb)>.25)
            throw new IOException("Mức tham chiếu lệch quá 0,25 dB. Kiểm tra đường tham chiếu riêng.");
    }

    public async Task Sequence(Profile p,bool armed,IProgress<string> progress,CancellationToken token)
    {
        pending=null;
        if (!armed || p.Complete || p.Applied.Count==1)
            throw new InvalidOperationException("Cần xác nhận phát và trạng thái EQ phải khớp với bản đã lưu.");
        if (store.Load(p.Id).Revision!=p.Revision) throw new IOException("Mở lại tiến độ mới nhất trước khi phát.");
        p.Setup.Validate();
        var setup=p.Setup;
        bool after=p.Applied.Count==2;
        var captures=after?p.After:p.Before;
        if (!after && p.Proposals.Length!=0) throw new InvalidOperationException("Kiểm tra đề xuất hiện tại.");
        var signal=captures.Count<3?MeasurementDsp.PinkNoise(1816,setup.Peak):[];
        while(captures.Count<3)
        {
            token.ThrowIfCancellationRequested();
            await CheckLive(p,token);
            int index=captures.Count;
            var route=setup.Route(Order[index]);
            string step=$"{(after?"Đo kiểm":"Đo ban đầu")} {index+1}/3 • {route.Path.Vi()}";
            progress.Report(step+" • chuẩn bị phát");
            await Task.Delay(750,token);
            var pair=await audio.MeasureAsync(Resolve(setup.Device),route,signal,
                new InlineProgress(t=>progress.Report($"{step} • {t/10.0:F1} / 11 s")),token);
            token.ThrowIfCancellationRequested();
            progress.Report(step+" • đã ngừng phát, đang kiểm tra hàm truyền");
            var run=AnalyzePair(setup.Device,route,setup.Peak,setup.Calibration,signal,pair,token);
            ValidateCapture(p,run,index,after);
            await CheckLive(p,token);
            token.ThrowIfCancellationRequested();
            if (after && index<2)
            {
                // Do not keep a failed paired measurement as the next restart point.
                var candidate=p with {After=[..captures,run]};
                _=Verification.Compare(candidate,index);
            }
            captures.Add(run);
            store.Save(p);
        }
        var matched=new AlignmentSet();
        foreach(var capture in captures) matched.Add(capture);
        var set=matched.Get();
        AlignmentReport? report=null;
        p.Note="";
        try { report=AlignmentAnalyzer.Analyze(set.Main,set.Sub,set.Combined,setup.Crossover); }
        catch(ArgumentException e) { p.Note="Chưa thể căn chỉnh • "+e.Message; }
        if (!after)
        {
            progress.Report("Đang phân tích căn chỉnh và tối ưu cả hai ngõ ra…");
            p.BaselineAlignment=report;
            p.Proposals=[PeqOptimizer.Fit(set.Main,setup.MainEq,token),PeqOptimizer.Fit(set.Sub,setup.SubEq,token)];
        }
        else
        {
            p.FinalAlignment=report;
            for(int i=0;i<2;i++) _=Verification.Compare(p,i);
            p.Complete=true;
        }
        token.ThrowIfCancellationRequested();
        store.Save(p);
    }

    private sealed class InlineProgress(Action<int> notify):IProgress<int>
    {
        public void Report(int value)=>notify(value);
    }

    public static AlignmentCapture AnalyzePair(UsbDevice device,Routing route,int peak,CalibrationPoint[] curve,
        float[] signal,CapturePair pair,CancellationToken token)
    {
        MeasurementDsp.VerifyReference(signal,pair.Reference);
        var trace=MeasurementDsp.Analyze(pair,curve,token);
        double power=0;
        for(int i=3*48000;i<9*48000;i++) power+=(double)pair.Reference[i]*pair.Reference[i];
        return new(device,route,peak,curve,10*Math.Log10(power/(6*48000)),trace);
    }

    public async Task<Review> Prepare(Profile p,Operation action,CancellationToken token)
    {
        pending=null;
        if (action==Operation.Apply && (p.Proposals.Length!=2 || p.Applied.Count>=2) ||
            action==Operation.Recall && !p.Complete || !Enum.IsDefined(action))
            throw new InvalidOperationException("Chưa thể thực hiện thao tác này ở bước hiện tại.");
        if (action==Operation.Apply) await CheckLive(p,token);
        var plans=new List<Plan>();
        for(int i=action==Operation.Apply?p.Applied.Count:0;i<2;i++)
        {
            var desk=controller(p.Desk,Order[i]);
            EqReview plan;
            if (action==Operation.Apply && p.Proposals[i].Filters.Length!=0)
                plan=await desk.PrepareAsync(EqAction.Apply,p.Proposals[i].Filters,i==0?p.Setup.MainEq:p.Setup.SubEq,token);
            else
                plan=await desk.PrepareRecallAsync(p.Desk,p.Original[i],action==Operation.Recall?p.Applied[i]:p.Original[i],token);
            if (action==Operation.Apply && !plan.Before.Same(p.Original[i])) throw new IOException("Trạng thái ban đầu đã thay đổi.");
            plans.Add(new(i,desk,plan));
        }
        return pending=new(p.Id,p.Revision,action,plans);
    }

    public async Task Commit(Profile p,Review review,bool approved,IProgress<string> progress,CancellationToken token)
    {
        var prior=pending;
        pending=null;
        if (!approved || prior==null || !ReferenceEquals(prior,review) || review.Session!=p.Id ||
            review.Revision!=p.Revision || store.Load(p.Id).Revision!=p.Revision)
            throw new InvalidOperationException("Cần xác nhận lại hồ sơ đã chọn.");
        if (review.Action==Operation.Apply) await CheckLive(p,token);
        foreach(var plan in review.Plans)
        {
            token.ThrowIfCancellationRequested();
            progress.Report($"Đang xác minh {Order[plan.Index].Vi()} • {review.Action.Vi()}");
            EqState live;
            if (plan.Review.Before.Same(plan.Review.Target))
            {
                live=await plan.Controller.ReadAsync(token);
                if (plan.Controller.RecoveryNeeded || !live.Same(plan.Review.Target)) throw new IOException("Ngõ ra thay đổi trong lúc xem trước.");
            }
            else live=await plan.Controller.CommitAsync(plan.Review,true,token);
            if (review.Action==Operation.Apply)
            {
                p.Applied.Add(live);
                store.Save(p);
            }
        }
        if (review.Action==Operation.Apply) await CheckLive(p,token);
    }
}
