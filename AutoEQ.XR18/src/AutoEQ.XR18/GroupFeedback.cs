using AutoEQ.Domain;
namespace AutoEQ.XR18;

public sealed record MicRoute(int Mic,int Usb,int Bus)
{
    public SpeakerPath Path=>Bus switch
    {
        0=>SpeakerPath.Mic1+(Mic-1),
        1=>SpeakerPath.SubBus1,
        _=>SpeakerPath.Bus2+(Bus-2)
    };
    public static void Validate(MicRoute[] routes)
    {
        if(routes.Length is <2 or >16 || routes.Any(r=>r.Mic is <1 or >16 || r.Usb is <1 or >18 || r.Bus is <0 or >6) ||
           routes.Select(r=>r.Mic).Distinct().Count()!=routes.Length || routes.Select(r=>r.Usb).Distinct().Count()!=routes.Length)
            throw new ArgumentException("Chọn 2–16 mic khác nhau, mỗi mic dùng một cổng USB riêng.");
    }
}

public sealed class GroupFeedback
{
    private readonly Dictionary<SpeakerPath,EqController.AutoSession> sessions=new();
    private readonly MicRoute[] routes;
    private bool running,ended,busy;
    private readonly HashSet<SpeakerPath> inflight=new();
    public IEnumerable<SpeakerPath> Changed=>sessions.Where(p=>p.Value.Steps>0).Select(p=>p.Key);
    public bool Complete=>sessions.Values.All(s=>s.Steps>0);
    public bool Used(SpeakerPath path)=>sessions[path].Steps>0;
    public string Describe(SpeakerPath path)=>$"{path.Destination()} • {sessions[path].Initial.Bands} dải";
    private GroupFeedback(MicRoute[] input)=>routes=input.ToArray();
    public static async Task<GroupFeedback> Preview(MicRoute[] routes,Func<SpeakerPath,EqController> create,CancellationToken token)
    {
        MicRoute.Validate(routes);
        var group=new GroupFeedback(routes);
        foreach(var path in group.routes.Select(r=>r.Path).Distinct())
        {
            try
            {
                var controller=create(path);
                if(controller.Output!=path) throw new IOException("Sai đích EQ.");
                group.sessions.Add(path,await controller.PreviewAutoAsync(1,token,true));
            }
            catch(Exception e) when(e is not OperationCanceledException){throw new IOException($"{path.Destination()} • {e.Message}",e);}
        }
        return group;
    }

    public async Task Arm(bool approved,CancellationToken token)
    {
        if(!approved || running || busy || ended) throw new InvalidOperationException("Cần duyệt lại phiên.");
        busy=true;
        try
        {
            foreach(var s in sessions.Values) await s.ArmAsync(true,token);
            running=true;
        }
        catch {Stop();throw;}
        finally {busy=false;}
    }
    public void Stop()
    {
        running=false;
        ended=true;
        foreach(var s in sessions.Values) s.Stop();
    }
    public async Task Apply(IReadOnlyDictionary<int,double> hits,Action<string> log,CancellationToken token)
    {
        if(!running || busy) throw new InvalidOperationException("Phiên đã khóa.");
        var reserved=new List<SpeakerPath>();
        try
        {
            var targets=hits.Select(h=>(route:routes.Single(r=>r.Mic==h.Key),filter:FeedbackEq.Filter(h.Value,1)))
                .GroupBy(h=>h.route.Path).Where(g=>!Used(g.Key)).ToArray();
            async Task Cut(IGrouping<SpeakerPath,(MicRoute route,Peq filter)> g)
            {
                string label=g.Key.Destination();
                if(g.Count()!=1){ log($"{label} • nhiều đề xuất cùng lúc, giữ nguyên.");return; }
                if(!inflight.Add(g.Key)){log($"{label} • đang xác minh, bỏ qua yêu cầu trùng.");return;}
                reserved.Add(g.Key);
                var h=g.Single();
                try
                {
                    var actual=await sessions[g.Key].CutAsync(h.filter,token);
                    log($"Mic {h.route.Mic:00} → {label} • {actual.Hz:F0} Hz • {actual.Gain:F1} dB • đã đọc lại");
                }
                catch(Exception e){log($"{label} • kiểm tra ghi dở trong EQ XR18 • {e.Message}");throw;}
            }
            await Task.WhenAll(targets.Select(Cut));
            if(Complete) Stop();
        }
        catch {Stop();throw;}
        finally{foreach(var p in reserved)inflight.Remove(p);}
    }
    public async Task Restore(bool approved,Action<string> log,CancellationToken token)
    {
        if(!approved || !ended || busy || inflight.Count>0 || !Changed.Any()) throw new InvalidOperationException("Dừng và xác nhận trả EQ.");
        busy=true;
        try
        {
            foreach(var path in Changed.ToArray())
            {
                try {await sessions[path].RestoreAsync(true,token);}
                catch {log($"Chưa trả được {path.Destination()}. Đối chiếu trong EQ XR18.");throw;}
                log($"Đã trả và xác minh • {path.Destination()}");
            }
        }
        finally {busy=false;}
    }
}
