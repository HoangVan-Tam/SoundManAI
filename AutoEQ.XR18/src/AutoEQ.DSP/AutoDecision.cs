using AutoEQ.Domain;

namespace AutoEQ.DSP;

// Three independent groups of three disjoint Welch estimates per decision.
public sealed class AutoDecision(AdvisorTarget target, AdvisorSample[]? reference=null)
{
    private readonly List<AdvisorSample[]> segments=new();
    private readonly List<Advice> votes=new();
    public Advice? Last {get;private set;}
    public int Count=>votes.Count*3+segments.Count;
    public string Reason {get;private set;}="Đang quan sát";

    public void Reset(string reason)
    {
        segments.Clear();
        votes.Clear();
        Last=null;
        Reason=reason;
    }

    public Peq? Observe(AdvisorSample[] input)
    {
        segments.Add(input);
        if(segments.Count<3) return null;
        var advice=EqAdvisor.Analyze(segments,target,reference);
        segments.Clear();
        if(advice.Coverage<32)
        {
            Reset("Thiếu vùng tin cậy • đếm lại từ đầu");
            return null;
        }
        Last=advice;
        votes.Add(advice);
        Reason=advice.Summary;
        if(votes.Count<3) return null;
        var match=advice.Bands.Select((b,i)=>(b,i))
            .Where(p=>p.b.Filter!=null && p.b.Hz is >=125 and <=8000 &&
                votes.All(v=>v.Bands[p.i].Filter!=null && v.Bands[p.i].Quality>=.9) &&
                votes.Max(v=>v.Bands[p.i].Error)-votes.Min(v=>v.Bands[p.i].Error)<=1.5)
            .OrderByDescending(p=>p.b.Error).FirstOrDefault().b;
        votes.Clear();
        if(match?.Filter==null)
        {
            Reason="Chưa có đỉnh trùng cả ba lượt • giữ nguyên";
            return null;
        }
        var cut=match.Filter with {Gain=-.5};
        var filter=PeakingBiquad.Create(cut);
        var cells=advice.Bands.Where(b=>b.Error!=null).ToArray();
        if(cells.Any(b=>b.Error<=-6 && filter.Db(b.Hz)<-.1) ||
            cells.Average(b=>Math.Pow(b.Error!.Value+filter.Db(b.Hz),2))>=advice.Before*advice.Before)
        {
            Reason="Không cải thiện hoặc ảnh hưởng hõm sâu • giữ nguyên";
            return null;
        }
        Reason=$"Đỉnh lặp lại {cut.Hz:F1} Hz • đủ điều kiện cắt 0,5 dB";
        return cut;
    }
}
