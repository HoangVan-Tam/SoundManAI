using AutoEQ.Domain;
namespace AutoEQ.XR18;

public sealed partial class BandDesk
{
    readonly Dictionary<int,FxMark> rackTimes=[];
    readonly Dictionary<int,FxMark> timeTrend=[];
    bool coordinated;
    async Task PrepareRackTimes(CancellationToken ct)
    {
        if(wire is MockStrip mock && marks.Count==0)
        {
            for(int s=1;s<=4;s++)
                foreach(int ms in s<=2?new[]{700,950,1200,1450,1700,1950,2200}:new[]{100,150,225,300,375,450,525,600,675,750})
                {
                    mock.Values[$"/fx/{s}/par/02"]=ms/3000f;
                    await LearnMark(s,2,s>=3,ms,ct,true);
                }
        }
        for(int s=1;s<=4;s++)
        {
            var options=marks.Where(m=>m.Slot==s && m.Type==rackTypes[s] && m.Delay==(s>=3)).OrderBy(m=>m.Ms).ToArray();
            if(options.Length<2 || options.Zip(options.Skip(1)).Any(pair=>pair.Second.Ms-pair.First.Ms>(s>=3?100:300)))
                throw new IOException($"FX {s} cần ≥ 2 mốc {(s>=3?"Time cách ≤ 100":"Decay cách ≤ 300")} ms.");
            if(s>=3 && options[0].Key==repeatNow[s].Key)
                throw new IOException($"FX {s} • Time và Feedback phải là hai nút khác nhau.");
            var raw=await wire.Read(options[0].Key,false,ct);
            rackTimes[s]=options.SingleOrDefault(m=>m.Raw==raw)??throw new IOException($"Đặt FX {s} về mốc thời gian đã đo.");
        }
    }

    // Only propose a step after two consecutive votes for the same calibrated point.
    List<SharedEdit> TimingSteps(Dictionary<int,VocalFxPlan> voices,bool ready,HashSet<int> waiting)
    {
        List<SharedEdit> steps=[];
        foreach(var (s,from) in rackTimes)
        {
            var group=voices.Values.Where(v=>v.Pick.Delay==s || v.Pick.Reverb==s).ToArray();
            if(group.Length==0){timeTrend.Remove(s);continue;}
            double target=from.Delay?group.Min(v=>v.TimeMs!.Value):group.Min(v=>v.DecayMs);
            var options=marks.Where(x=>x.Slot==s).OrderBy(x=>x.Ms).ToArray();
            var best=options.MinBy(x=>Math.Abs(x.Ms-target))!;
            if(from.Delay && Math.Abs(from.Ms-target)>target*.08)waiting.Add(s);
            if(!ready || from.Delay && (!waiting.Contains(s) || Math.Abs(best.Ms-target)>target*.08))
            {timeTrend.Remove(s);continue;}
            bool confirmed=timeTrend.GetValueOrDefault(s)==best;
            timeTrend[s]=best;
            if(!confirmed || best==from || changed.Count(c=>c.Shared?.From.Slot==s)>=16)continue;
            // Retiming an audible delay can produce a pitch sweep. Close managed sends first.
            if(from.Delay && rackNow.Any(pair=>pair.Key.Slot==s && pair.Value>0))continue;
            var to=options[Array.IndexOf(options,from)+Math.Sign(best.Ms-from.Ms)];
            var edit=new SharedEdit(from,to);
            edit.Validate();steps.Add(edit);
        }
        return steps;
    }
    public string RackSummary=>string.Join(" • ",rackTimes.OrderBy(x=>x.Key).Select(x=>
        $"FX {x.Key} {x.Value.Ms} ms"+(x.Key>=3?$" / {repeatNow[x.Key].Percent}%":"")));
}
