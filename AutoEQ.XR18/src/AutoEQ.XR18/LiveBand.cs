using AutoEQ.Domain;
namespace AutoEQ.XR18;

public sealed partial class BandDesk
{
    private readonly Dictionary<int,BandChange> last=[];
    private readonly Dictionary<int,EqState> eqBaseline=[];
    private readonly HashSet<int> previous=[];
    public SectionTracker Passage {get;private set;}=new();
    private bool armed,twoWay,combined;
    private readonly Dictionary<int,int> deficits=[];
    public string LiftStatus {get;private set;}="";

    public async Task ArmLive(BandSource[] sources,int slot,bool consent,CancellationToken token,bool allowLift=false)
    {
        ClearShield();timing=false;combined=false;processors.Clear();armed=false;twoWay=allowLift;PauseLive();
        if(!consent || sources.Any(s=>s.Channel>16))throw new IOException("Cần duyệt nguồn mono trước.");
        if(wire is MockStrip mock && slot>0)
            foreach(var s in sources)mock.Values.TryAdd($"/ch/{s.Channel:00}/mix/{slot+6:00}/level",BandLevels.Raw(twoWay && s.Kind==Instrument.Lead?-22:-15));
        await Prepare(sources,slot,false,true,token);
        approved=false;
        ducked.Clear();last.Clear();previous.Clear();eqBaseline.Clear();
        foreach(var (c,d,_) in plan)
        {
            last.Add(c.Source.Channel,c with{NextFader=c.Fader,NextSend=c.Send});
            eqBaseline.Add(c.Source.Channel,await d.ReadAsync(token));
        }
        plan.Clear();armed=true;
    }

    public void PauseLive(){masking.Clear();underTarget.Clear();singingRounds=restRounds=0;Passage=new();timeTrend.Clear();rackTrend.Clear();proposedFx.Clear();fxTrend.Clear();masked.Clear();wetStreak.Clear();previous.Clear();deficits.Clear();streak.Clear();stable.Clear();}

    public async Task ArmFull(BandSource[] sources,int slot,bool consent,CancellationToken token)
    {
        await ArmLive(sources,slot,consent,token,true);
        armed=false;
        combined=true;
        await LoadProcessors(ProcessorMode.Both,token);
    }

    public async Task ArmComplete(BandSource[] sources,int slot,bool consent,CancellationToken token)
    {
        await ArmFull(sources,slot,consent,token);
        await LoadTiming(token);
    }

    public Task StepComplete(BandSource[] sources,Dynamics[] stats,double mainPeak,double roomPeak,
        CancellationToken token,Action? guardLift=null)
        =>StepMix(sources,_=>{},token,mainPeak,roomPeak,guardLift,stats,true);

    public Task StepFull(BandSource[] sources,Dynamics[] stats,double mainPeak,double roomPeak,
        CancellationToken token,Action? guardLift=null)
        =>StepMix(sources,_=>{},token,mainPeak,roomPeak,guardLift,stats);

    public Task StepLive(BandSource[] sources,Action<string> log,CancellationToken token,double mainPeak=0,double roomPeak=0,Action? guardLift=null)
    {
        return StepMix(sources,log,token,mainPeak,roomPeak,guardLift,null);
    }

    private async Task StepMix(BandSource[] sources,Action<string> log,CancellationToken token,
        double mainPeak,double roomPeak,Action? guardLift,Dynamics[]? stats,bool complete=false,FxCue[]? liveCues=null)
    {
        if(integrated!=(liveCues!=null) || fxOnly || frozen || complete!=timing || combined!=(stats!=null) || (!combined && processors.Count!=0) || !armed || busy)throw new IOException("Cần duyệt lại phiên.");
        armed=false;approved=false;plan.Clear();
        if(stats!=null && stats.Length!=sources.Length || sources.Length!=last.Count || sources.Select(s=>s.Channel).Distinct().Count()!=last.Count ||
            sources.Any(s=>!last.TryGetValue(s.Channel,out var old) || old.Source.Kind!=s.Kind ||
                !double.IsFinite(s.Peak+s.Level+s.Excess) || s.Peak>=-3))
            throw new IOException("Nguồn đã đổi hoặc quá tải. Đo lại.");
        double Output(BandSource s)=>s.Level+BandLevels.Db(last[s.Channel].Fader);
        var active=sources.Where(s=>s.Level>=-55).ToArray();
        var leads=active.Where(s=>s.Kind==Instrument.Lead).ToArray();
        double aim=leads.Length>0?leads.Average(Output):active.Length>1?
            active.Select(s=>Output(s)-s.Kind.Offset()).Order().ElementAt((active.Length-1)/2):double.PositiveInfinity;
        Passage.Observe(sources.Sum(s=>Math.Pow(10,s.Level/10)));
        // Tighten only the accompaniment cut threshold, never authorize a lift.
        double cutAim=aim+Passage.Advance(.5);
        bool vocal=sources.Any(s=>s.Voice!=null);
        if(sources.Any(s=>(s.Voice==null)!=(last[s.Channel].Source.Voice==null) ||
            s.Voice!=null && (s.Kind is not (Instrument.Lead or Instrument.Backing) || s.Voice.Focus!=last[s.Channel].Source.Voice!.Focus)))
            throw new IOException("Giọng hoặc đường dẫn thay đổi. Đo lại.");
        var hot=active.Where(s=>s.Excess>=3 && (!vocal || s.Voice?.Allows(s.Excess)==true)).Select(s=>s.Channel).ToHashSet();
        bool headroom=twoWay && !afterAlarm && mainPeak is >=-60 and <=-12 && roomPeak is >=-65 and <=-12 &&
            sources.All(s=>s.Peak<=-12 && s.Peak>=s.Level);
        if(stats!=null)PlanThresholds(sources,stats,mainPeak,roomPeak,headroom);
        LiftStatus=!twoWay?"Chỉ giảm":!headroom?"Khóa tăng • kiểm tra đỉnh":"Chờ thiếu 3 lượt";
        foreach(var s in sources)
        {
            bool weak=headroom && (!vocal || s.Voice?.Allows(s.Excess)==true) && s.Excess is >=-6 and <=-3 && s.Level>=-42;
            deficits[s.Channel]=weak?Math.Min(3,deficits.GetValueOrDefault(s.Channel)+1):0;
        }
        foreach(var input in active.Where(s=>previous.Contains(s.Channel) && hot.Contains(s.Channel) || deficits[s.Channel]>=3))
        {
            int n=input.Channel;
            var s=input with{Excess=Math.Min(6,input.Excess)};
            var c=last[n] with{Source=s,Before=null,After=null};
            var history=changed.Where(v=>v.Source.Channel==n && v.Threshold==null && v.Timing==null && v.Shield==null && v.Shared==null && v.Repeat==null && v.FxReason==null).ToArray();
            double f=BandLevels.Db(c.Fader),send=BandLevels.Db(c.Send);
            bool lift=s.Excess<0;
            if(lift && !vocal)
            {
                // No stacking or chasing a prior cut in the same session.
                if(history.Length!=0){LiftStatus="Đã khóa tăng lặp";continue;}
                LiftStatus="Đủ 3 lượt • xét tăng";
                var others=active.Where(v=>v.Channel!=n).Select(v=>Output(v)-v.Kind.Offset()).Order().ToArray();
                double goal=s.Kind==Instrument.Lead && others.Length>0?others[(others.Length-1)/2]:aim+s.Kind.Offset();
                if(others.Length>0 && f is >=-35 and <=-1 && Output(s)<goal-2)
                    c=c with{NextFader=BandLevels.Raw(f+.5)};
                if(c.Slot>0 && s.Kind.Send() is double wet && send is >=-36 and <=-19 && send<wet-1)
                    c=c with{NextSend=BandLevels.Raw(send+.5)};
            }
            else if(!vocal && s.Kind!=Instrument.Lead && Output(s)>cutAim+s.Kind.Offset()+2 && f>=-44.5 &&
                history.Count(v=>v.NextFader!=v.Fader)<3)
                c=c with{NextFader=BandLevels.Raw(f-.5)};
            if(!vocal && !lift && c.Slot>0 && s.Kind.Send() is double target && send>target+.5 && history.Count(v=>v.NextSend!=v.Send)<3)
                c=c with{NextSend=BandLevels.Raw(send-1)};
            if(Locked(n,LiveControl.Fader))c=c with{NextFader=c.Fader};
            if(Locked(n,LiveControl.Fx))c=c with{NextSend=c.Send};
            var d=wire.Controller(s);
            var state=await d.ReadAsync(token);
            if(!state.Same(eqBaseline[n]))throw new IOException($"{s.Label} đã đổi EQ. Dừng.");
            EqReview? eq=null;
            if((smart==null || liveCues==null || smart.AllowsEq(s)) && !Locked(n,LiveControl.Eq) && !(afterAlarm && shields.TryGetValue(s.Path,out var protectedEq) && protectedEq.Steps>0) && !history.Any(v=>v.Before!=null) && state.Values["on"]==1 && !state.Linked &&
                Enumerable.Range(1,4).Count(i=>state.Type(i)==2 && state.Flat(i))>Reserved(s.Path) &&
                !Enumerable.Range(1,4).Any(i=>state.Type(i)==2 && !state.Flat(i) && Math.Abs(Math.Log2(state.Band(i).Hz/s.Tone.Hz))<.45))
            {
                eq=lift?await d.PrepareLift(s,token):await d.PrepareAsync(EqAction.Apply,[s.Cut!],new EqSettings(s.Path,50,12000,new()),token);
                if(!eq.Before.Same(state))throw new IOException("EQ vừa thay đổi.");
                c=c with{Before=state,After=eq.Target};
            }
            if(eq!=null || c.NextFader!=c.Fader || c.NextSend!=c.Send)plan.Add((c,d,eq));
        }
        if(vocal)PlanVoiceBalance(active,cutAim,Output);
        previous.Clear();previous.UnionWith(hot);
        if(complete)
        {
            PlanTiming(sources,stats!,headroom);
            LiftStatus=afterAlarm?"Sau hú • chỉ giảm":headroom?$"{processors.Count} bộ phù hợp • {plan.Count(p=>p.change.Timing!=null)} chỉnh nâng cao":"Giữ phần nâng cao • kiểm tra đỉnh";
        }
        if(liveCues!=null)
        {
            // Alternate advanced processor edits with FX opportunities. Do not tune a
            // singing channel on a spoken interlude or a low-confidence prediction.
            foreach(var cue in liveCues)
            {
                int n=cue.Channel;
                bool uncertain=cue.Activity==VocalActivity.Unknown ||
                    cue.Activity==VocalActivity.Speech && last[n].Source.Kind!=Instrument.Speech;
                plan.RemoveAll(p=>p.change.Source.Channel==n && (uncertain ||
                    integratedRound%2==0 && p.change.Timing!=null));
                if(!uncertain)continue;
                previous.Remove(n);deficits.Remove(n);
                foreach(var k in streak.Keys.Where(k=>k.Item1==n).ToArray())streak.Remove(k);
                foreach(var k in stable.Keys.Where(k=>k.Item1==n).ToArray())stable.Remove(k);
            }
        }
        if(liveCues is {Length:>0})
        {
            if(smart is {} options)SmartPriority(sources,liveCues,headroom,options);
            else PlanPriority(sources,liveCues,headroom);
        }
        if(plan.Count>0)
        {
            if(combined)
            {
                // Changes to thresholds use the pre-mix fader/send snapshot and run first.
                // Do not raise the mix and relax dynamics together on the same channel.
                var lifted=plan.Where(p=>p.change.Timing==null && p.change.Threshold==null && p.change.Source.Excess<0)
                    .Select(p=>p.change.Source.Channel).ToHashSet();
                plan.RemoveAll(p=>p.change.Threshold is {} t && Relaxes(t) && lifted.Contains(p.change.Source.Channel));
            }
            if(plan.Any(p=>p.change.NextFader>p.change.Fader || p.change.Timing!=null || (p.change.Threshold is {} t?Relaxes(t):p.change.Source.Excess<0)))guardLift?.Invoke();
            token.ThrowIfCancellationRequested();
            approved=true;
            await CommitBatch(true,log,token,true);
            foreach(var (c,_,eq) in plan)
            {
                if(c.Timing!=null){await RefreshTiming(c,token);DisplayRevision++;continue;}
                if(c.Threshold!=null)
                {
                    await RefreshThreshold(c,token);DisplayRevision++;
                    if(complete && !c.Threshold.Gate)stable.Remove((c.Source.Channel,Knob.Makeup));
                    continue;
                }
                var f=await wire.Read(c.FaderKey,false,token);
                var fx=c.Slot==0?0:await wire.Read(c.SendKey,false,token);
                if(Math.Abs(f-c.NextFader)>.0011 || Math.Abs(fx-c.NextSend)>.0011)throw new IOException("Mixer vừa thay đổi.");
                if(c.Priority)
                {
                    if(c.NextFader<c.Fader)ducked[c.Source.Channel]=(c.Fader,f);
                    else ducked.Remove(c.Source.Channel);
                }
                last[c.Source.Channel]=c with{Priority=false,Fader=f,NextFader=f,Send=fx,NextSend=fx};
                if(eq!=null)eqBaseline[c.Source.Channel]=changed.Last(v=>v.Source.Channel==c.Source.Channel && v.After!=null).After!;
                DisplayRevision++;
            }
        }
        armed=true;
    }

    private static bool Relaxes(ThresholdStep t)=>t.Gate?t.After<t.Before:t.After>t.Before;
    public int UpdatedChannels=>plan.Select(p=>p.change.Source.Channel).Distinct().Count();
    public int UpdatedControls=>plan.Sum(p=>(p.eq!=null?1:0)+(p.change.Fader!=p.change.NextFader?1:0)+
        (p.change.Send!=p.change.NextSend?1:0)+(p.change.Threshold!=null || p.change.Timing!=null?1:0));
}
