using AutoEQ.Domain;
namespace AutoEQ.XR18;

internal sealed record RepeatMark(int Slot,int Type,int Parameter,int Percent,float Raw)
{
    public string Key=>$"/fx/{Slot}/par/{Parameter:00}";
    public void Validate()
    {
        if(Slot is not (3 or 4) || Type is <0 or >60 || Parameter is <1 or >16 ||
           Percent is <0 or >20 || Raw is not (>=0 and <=1))
            throw new IOException("Chọn FX 3 hoặc 4, đúng nút Feedback và mốc 0–20%.");
    }
}
internal sealed record RepeatEdit(RepeatMark From,RepeatMark To)
{
    public void Validate()
    {
        From.Validate();To.Validate();
        if(From.Type!=To.Type || From.Key!=To.Key || Math.Abs(To.Percent-From.Percent)>5 ||
            (To.Percent-From.Percent)*(To.Raw-From.Raw)<=0)throw new IOException("Mốc Feedback không hợp lệ.");
    }
}
public sealed partial class BandDesk
{
    readonly List<RepeatMark> repeats=[];
    readonly Dictionary<int,RepeatMark> repeatNow=[];
    readonly Dictionary<int,int> rackTypes=[];
    readonly Dictionary<(int Channel,int Slot),float> rackStart=[],rackNow=[];
    readonly Dictionary<int,FxSelection> rackTrend=[];
    public string RepeatSummary=>string.Join(" • ",repeats.GroupBy(x=>x.Slot).Select(g=>
        $"FX {g.Key} P{g.First().Parameter:00} loại {g.First().Type}: {string.Join(", ",g.Select(x=>x.Percent).Order())}%"));
    public void ClearRepeats(){repeats.Clear();rackTypes.Clear();rackTrend.Clear();repeatNow.Clear();}
    public async Task LearnRepeat(int slot,int parameter,int percent,CancellationToken ct)
    {
        if(Pending || busy)throw new IOException("Kết thúc phiên trước khi đo.");
        var point=new RepeatMark(slot,0,parameter,percent,0);
        point.Validate();
        await wire.Identify(ct);
        point=point with{Type=await EffectType(slot,ct),Raw=await wire.Read(point.Key,false,ct)};
        point.Validate();
        if(await wire.Read(point.Key,false,ct)!=point.Raw || await EffectType(slot,ct)!=point.Type ||
            repeats.Any(p=>p.Slot==slot && (p.Type!=point.Type || p.Parameter!=parameter ||
                (point.Raw-p.Raw)*(percent-p.Percent)<=0 || Math.Abs(point.Raw-p.Raw)<.003)))
            throw new IOException("Mốc không nhất quán. Kiểm tra P, loại FX và thay đổi duy nhất Feedback.");
        repeats.Add(point);
    }
    static string RackKey(int n,int s)=>$"/ch/{n:00}/mix/{s+6:00}/level";
    public async Task PrepareRack(int[] channels,CancellationToken ct,bool combine=false)
    {
        if(Pending || busy || channels.Length==0 || channels.Any(n=>n is <1 or >16) ||
            channels.Distinct().Count()!=channels.Length)throw new IOException("Kiểm tra mic và phiên trước.");
        coordinated=combine;rackTimes.Clear();timeTrend.Clear();
        rackTrend.Clear();rackNow.Clear();rackStart.Clear();rackTypes.Clear();repeatNow.Clear();
        if(wire is MockStrip demo && repeats.Count==0)
        {
            for(int s=1;s<=4;s++)
            {
                demo.Values[$"/fx/{s}/type"]=s;
                foreach(int n in channels)demo.Values.TryAdd(RackKey(n,s),BandLevels.Raw(s<=2?-21:-27));
                if(s<3)continue;
                foreach(int percent in new[]{0,5,10,15,20})
                {
                    demo.Values[$"/fx/{s}/par/05"]=percent/100f;
                    await LearnRepeat(s,5,percent,ct);
                }
            }
        }
        await wire.Identify(ct);
        for(int s=1;s<=4;s++)
        {
            int type=await EffectType(s,ct);
            if(rackTypes.ContainsValue(type))throw new IOException("Bốn ô FX phải dùng bốn chương trình khác nhau.");
            rackTypes.Add(s,type);
            if(s>=3)
            {
                var points=repeats.Where(x=>x.Slot==s && x.Type==type).OrderBy(x=>x.Percent).ToArray();
                if(points.Length<2 || points[0].Percent!=0 || points.Zip(points.Skip(1)).Any(p=>p.Second.Percent-p.First.Percent>5))
                    throw new IOException($"FX {s} cần mốc 0% và các mốc tăng tối đa 5 điểm phần trăm.");
                float raw=await wire.Read(points[0].Key,false,ct);
                repeatNow[s]=points.SingleOrDefault(p=>p.Raw==raw)??throw new IOException($"Đặt Feedback FX {s} về mốc đã đo.");
            }
            foreach(int n in channels)
            {
                float v=await wire.Read(RackKey(n,s),false,ct);
                if((autoRack?v>BandLevels.Raw(s<=2?-21:-27)+.0011f:BandLevels.Db(v) is < -40 or > -15) || await wire.Read($"/ch/{n:00}/mix/{s+6:00}/tap",true,ct)!=4)
                    throw new IOException($"CH {n:00} • FX {s} cần POST và mức gửi đã duyệt từ −40 đến −15 dB.");
                rackNow[(n,s)]=v;
                rackStart[(n,s)]=autoRack?BandLevels.Raw(s<=2?-21:-27):v;
            }
        }
        if(coordinated)await PrepareRackTimes(ct);
    }
    public async Task VerifyRack(CancellationToken ct)
    {
        if(rackTypes.Count!=4 || repeatNow.Count!=2 || rackNow.Count==0)throw new IOException("Đo lại bộ FX.");
        await wire.Identify(ct);
        foreach(var (slot,type) in rackTypes)
            if(await EffectType(slot,ct)!=type)throw new IOException($"FX {slot} đã đổi loại.");
        if(coordinated && rackTimes.Count!=4)throw new IOException("Đo lại thời gian cho cả bốn FX.");
        foreach(var m in rackTimes.Values)
            if(await wire.Read(m.Key,false,ct)!=m.Raw)throw new IOException($"Thời gian FX {m.Slot} đã đổi bên ngoài.");
        if(autoRack && (await wire.Read(AutoFxMap.Key(3,11),false,ct)!=repeatNow[3].Raw ||
           await wire.Read(AutoFxMap.Key(4,13),true,ct)!=0 || await wire.Read(AutoFxMap.Key(3,3),true,ct)!=0))
            throw new IOException("Feedback phải hoặc X-FEED đã thay đổi.");
        foreach(var p in repeatNow.Values)
            if(await wire.Read(p.Key,false,ct)!=p.Raw)throw new IOException($"Feedback FX {p.Slot} đã đổi ngoài ứng dụng.");
        foreach(var ((n,s),raw) in rackNow)
            if(await wire.Read(RackKey(n,s),false,ct)!=raw ||
                await wire.Read($"/ch/{n:00}/mix/{s+6:00}/tap",true,ct)!=4)
                throw new IOException($"CH {n:00} • FX {s} đã đổi. Dừng ghi.");
    }

    public Task StepRack(FxCue[] cues,Genre genre,FxAcoustics env,Action guard,CancellationToken ct,VoiceSpace[]? spaces=null)
        =>RunRack(cues,genre,env,guard,ct,spaces,null);

    async Task RunRack(FxCue[] cues,Genre genre,FxAcoustics env,Action guard,CancellationToken ct,
        VoiceSpace[]? spaces,HashSet<int>? holdIncreases)
    {
        if(!armed || busy || frozen || (holdIncreases==null?!fxOnly:!integrated) || !cues.Select(c=>c.Channel).Order().SequenceEqual(fxOrigin.Keys.Order()) ||
           !rackStart.Keys.Select(k=>k.Channel).Distinct().Order().SequenceEqual(fxOrigin.Keys.Order()))
            throw new IOException("Chưa duyệt đúng nhóm mic FX.");
        armed=false;plan.Clear();
        bool holdShared=holdIncreases?.Count>0 || cues.Any(c=>c.Pause);
        BandChange RackChange(int n)=>last[n] with{Before=null,After=null};
        await VerifyRack(ct);
        var stable=new Dictionary<int,FxSelection>();
        var voices=new Dictionary<int,VocalFxPlan>();
        if(coordinated && spaces!=null && spaces.Length!=16)throw new IOException("Thiếu cấu hình giọng.");
        foreach(var cue in cues)
        {
            int n=cue.Channel;
            var pick=cue.Pause?new FxSelection(0,0,0):FxSelection.Choose(genre,last[n].Source.Kind,cue.Activity,env);
            if(pick==null || Locked(n,LiveControl.Fx)){rackTrend.Remove(n);continue;}
            if(coordinated && !cue.Pause)voices[n]=VocalFxPlan.Choose(genre,last[n].Source.Kind,cue.Activity,env,spaces?[n-1]??VoiceSpace.Natural)!.Adapt(cue.Mood,env);
            if(rackTrend.GetValueOrDefault(n)==pick)stable[n]=pick;
            rackTrend[n]=pick;
        }
        using var hold=Guard();
        int before=changed.Count;
        async Task<float> Write(BandChange c,string key,float old,float next)
        {
            await Check(c,ct);
            if(await wire.Read(key,false,ct)!=old)throw new IOException($"{key} đã đổi.");
            guard();ct.ThrowIfCancellationRequested();
            changed.Add(c);Save();
            await Set(c,key,old,next,ct);
            var actual=await wire.Read(key,false,ct);
            if(Math.Abs(actual-next)>.0011 || next==0 && actual!=0)throw new IOException("Đọc lại FX không khớp.");
            changed[^1]=changed[^1] with{Verified=true};
            return actual;
        }
        var waiting=new HashSet<int>();
        if(coordinated)
        {
            var steps=TimingSteps(voices,voices.Count==cues.Length && !afterAlarm,waiting);
            if(stable.Count==cues.Length && !afterAlarm && !holdShared)
            foreach(var step in steps)
            {
                int slot=step.From.Slot;
                var owner=voices.First(x=>x.Value.Pick.Reverb==slot || x.Value.Pick.Delay==slot).Key;
                var c=RackChange(owner) with{Shared=step};
                if(await Write(c,step.From.Key,step.From.Raw,step.To.Raw)!=step.To.Raw)
                    throw new IOException("Đọc lại thời gian FX không đúng mốc.");
                rackTimes[slot]=step.To;
                timeTrend.Remove(slot);
            }
        }
        // Feedback is shared. The most restrictive active voice wins.
        if(stable.Count==cues.Length && !afterAlarm && !holdShared)
        foreach(int s in new[]{3,4})
        {
            int limit=stable.Values.Where(p=>p.Delay==s).Select(p=>p.Feedback).DefaultIfEmpty(0).Min();
            if(waiting.Contains(s))limit=0;
            var from=repeatNow[s];
            var points=repeats.Where(p=>p.Slot==s).OrderBy(p=>p.Percent).ToArray();
            var goal=points.Last(p=>p.Percent<=limit);
            if(goal==from || changed.Count(c=>c.Repeat?.From.Slot==s && c.Repeat.From.Parameter==from.Parameter)>=16)continue;
            var to=points[Array.IndexOf(points,from)+Math.Sign(goal.Percent-from.Percent)];
            var edit=new RepeatEdit(from,to);
            edit.Validate();
            var c=RackChange(cues[0].Channel) with{Repeat=edit};
            if(await Write(c,from.Key,from.Raw,to.Raw)!=to.Raw)throw new IOException("Feedback không đúng mốc.");
            if(autoRack && s==3)
            {
                var right=new RepeatEdit(edit.From with{Parameter=11},edit.To with{Parameter=11});
                right.Validate();
                if(await Write(c with{Repeat=right},right.From.Key,from.Raw,to.Raw)!=to.Raw)
                    throw new IOException("Feedback phải chưa đúng mốc.");
            }
            repeatNow[s]=to;
        }
        // Never reopen a send if its sibling is still on or the approved delay changed.
        foreach(var (n,pick) in stable)
        {
            foreach(int s in Enumerable.Range(1,4).OrderBy(s=>s==pick.Reverb || s==pick.Delay))
            {
                var key=(n,s);
                float old=rackNow[key],cap=rackStart[key];
                bool selected=s==pick.Reverb || s==pick.Delay;
                if(s>=3 && selected && (waiting.Contains(s) || repeatNow[s].Percent>pick.Feedback))selected=false;
                if(changed.Count(c=>c.Source.Channel==n && c.Slot==s && c.Send!=c.NextSend)>=24)continue;
                double ceiling=BandLevels.Db(cap);
                var expression=cues.First(x=>x.Channel==n);
                bool speaking=expression.Pause || last[n].Source.Kind==Instrument.Speech || cues.First(x=>x.Channel==n).Activity==VocalActivity.Speech;
                double goal=ceiling-(speaking?6:0);
                if(coordinated && !expression.Pause)goal=Math.Min(goal,s<=2?voices[n].ReverbDb:voices[n].DelayDb);
                if(integrated && smart!=null && !speaking && cap>0)goal=smart.Wet(goal,ceiling);
                if(expression.SendCut is >0 and <=6)goal=Math.Max(-40,goal-expression.SendCut);
                float next=!selected?0:old==0?BandLevels.Raw(goal-6):
                    Math.Min(cap,BandLevels.Raw(Math.Clamp(goal,BandLevels.Db(old)-3,BandLevels.Db(old)+3)));
                if(Math.Abs(next-old)<.0012 || next>old && (afterAlarm || speaking || holdIncreases?.Contains(n)==true ||
                   rackNow[(n,s%2==1?s+1:s-1)]!=0))continue;
                if(next>old)
                {
                    if(coordinated && await wire.Read(rackTimes[s].Key,false,ct)!=rackTimes[s].Raw)
                        throw new IOException("Thời gian FX đã đổi. Dừng mở Send.");
                    int sibling=s%2==1?s+1:s-1;
                    if(await wire.Read(RackKey(n,sibling),false,ct)!=0 ||
                       s>=3 && await wire.Read(repeatNow[s].Key,false,ct)!=repeatNow[s].Raw)
                        throw new IOException("Đường gửi hoặc Feedback đã đổi. Dừng mở FX.");
                }
                var c=RackChange(n) with{Slot=s,FxType=rackTypes[s],Send=old,NextSend=next,
                    FxReason=FxSelection.Name(s)+(selected?" • chọn":" • ngắt gửi")};
                rackNow[key]=await Write(c,c.SendKey,old,next);
                DisplayRevision++;
                if(rackNow[key]>cap+.0011f)throw new IOException("FX vượt mốc đầu phiên.");
            }
        }
        LiftStatus=$"FX • {changed.Count-before} thay đổi • {stable.Count}/{cues.Length} mic ổn định"+(afterAlarm?" • chỉ giảm sau hú":"")+
            (coordinated?" • "+RackSummary+(waiting.Count>0?" • giữ tắt Delay chưa khớp nhịp":""):"");
        armed=true;
    }
}
