using AutoEQ.Domain;
namespace AutoEQ.XR18;

public sealed record FxMark(int Slot,int Parameter,int Type,bool Delay,int Ms,float Raw)
{
    public string Key=>$"/fx/{Slot}/par/{Parameter:00}";
    public void Validate()
    {
        if(Slot is <1 or >4 || Parameter is <1 or >16 || Type is <0 or >60 ||
           Raw is not (>=0 and <=1) || (Delay?Ms is <80 or >800:Ms is <700 or >2500))
            throw new IOException("Mốc ngoài phạm vi • Decay 700–2500 ms, Delay 80–800 ms.");
    }
}
internal sealed record SharedEdit(FxMark From,FxMark To)
{
    public void Validate()
    {
        From.Validate();To.Validate();
        if(From.Key!=To.Key || From.Delay!=To.Delay || From.Type!=To.Type ||
            (To.Ms-From.Ms)*(To.Raw-From.Raw)<=0)
            throw new IOException("Sai cặp mốc FX.");
    }
}

public sealed partial class BandDesk
{
    readonly List<FxMark> marks=[];
    readonly Dictionary<bool,FxMark> currentFx=[];
    readonly Dictionary<bool,FxMark> proposedFx=[];
    public string MarkSummary=>string.Join(" • ",marks.GroupBy(m=>m.Slot).Select(g=>
        $"FX {g.First().Slot} {(g.First().Delay?"Delay":"Decay")} P{g.First().Parameter:00} loại {g.First().Type}: {string.Join(", ",g.OrderBy(m=>m.Ms).Select(m=>m.Ms))} ms"));
    public void ClearMarks(){rackTimes.Clear();timeTrend.Clear();marks.Clear();currentFx.Clear();proposedFx.Clear();}
    async Task<int> EffectType(int slot,CancellationToken ct)
    {
        if(await wire.Read($"/fx/{slot}/insert",true,ct)!=0)throw new IOException("FX đang Insert. Chỉ dùng FX Send.");
        return (int)await wire.Read($"/fx/{slot}/type",true,ct);
    }
    public async Task LearnMark(int slot,int parameter,bool delay,int ms,CancellationToken ct,bool rack=false)
    {
        if(Pending || busy)throw new IOException("Kết thúc phiên trước khi lấy mốc.");
        var m=new FxMark(slot,parameter,0,delay,ms,0);
        m.Validate();
        await wire.Identify(ct);
        m=m with{Type=await EffectType(slot,ct),Raw=await wire.Read(m.Key,false,ct)};
        m.Validate();
        if(await wire.Read(m.Key,false,ct)!=m.Raw || await EffectType(slot,ct)!=m.Type ||
           marks.Any(x=>(rack?x.Slot==slot:x.Delay==delay) ? x.Delay!=delay || x.Key!=m.Key || x.Type!=m.Type ||
               (x.Ms-m.Ms)*(x.Raw-m.Raw)<=0 || Math.Abs(x.Raw-m.Raw)<.003 : x.Slot==slot || x.Type==m.Type))
            throw new IOException("Mốc trùng hoặc không nhất quán. Kiểm tra loại FX, số P và giá trị trong X AIR Edit.");
        marks.Add(m);
    }
    public async Task PrepareShared(int reverb,int delay,CancellationToken ct)
    {
        currentFx.Clear();proposedFx.Clear();
        if(reverb==delay || reverb is <1 or >4 || delay is <1 or >4)throw new IOException("Chọn hai FX khác nhau.");
        if(wire is MockStrip mock && marks.Count==0)
        {
            foreach(bool echo in new[]{false,true})
            {
                int slot=echo?delay:reverb;
                mock.Values[$"/fx/{slot}/type"]=echo?10:0;
                foreach(int ms in echo?new[]{150,225,300,375,450,525,600}:new[]{700,950,1200,1450,1700,1950,2200})
                {
                    mock.Values[$"/fx/{slot}/par/02"]=ms/3000f;
                    await LearnMark(slot,2,echo,ms,ct);
                }
            }
        }
        await wire.Identify(ct);
        foreach(bool echo in new[]{false,true})
        {
            var group=marks.Where(x=>x.Delay==echo && x.Slot==(echo?delay:reverb)).ToArray();
            if(group.Length<2)throw new IOException("Cần ít nhất hai mốc cho mỗi FX trước khi đo cả ban.");
            var first=group[0];
            float actual=await wire.Read(first.Key,false,ct);
            if(await EffectType(first.Slot,ct)!=first.Type || group.FirstOrDefault(x=>x.Raw==actual) is not {} match)
                throw new IOException($"Đặt FX {first.Slot} về một mốc đã đo, kiểm tra lại loại FX.");
            currentFx[echo]=match;
        }
    }

    public async Task VerifyShared(CancellationToken ct)
    {
        if(currentFx.Count!=2)throw new IOException("Đo lại hai bộ FX.");
        await wire.Identify(ct);
        foreach(var m in currentFx.Values)
            if(await EffectType(m.Slot,ct)!=m.Type || await wire.Read(m.Key,false,ct)!=m.Raw)
                throw new IOException($"FX {m.Slot} đã đổi bên ngoài. Dừng ghi và kiểm tra bàn.");
    }

    public async Task FollowShared(FxCue[] cues,FxRecipe recipe,int channel,bool roomKnown,Action guard,CancellationToken ct)
    {
        if(!armed || !fxOnly || busy || currentFx.Count!=2 || !fxOrigin.ContainsKey(channel))
            throw new IOException("Chưa duyệt hai bộ FX.");
        bool sourceMismatch()=>last[channel].Slot!=currentFx[false].Slot ||
            last[channel].FxType!=currentFx[false].Type || cues.Select(x=>x.Channel).Distinct().Count()!=fxOrigin.Count;
        if(sourceMismatch() || afterAlarm || frozen || fxOrigin.Keys.Any(n=>Locked(n,LiveControl.Fx)) ||
           cues.Length!=fxOrigin.Count || cues.Any(x=>!fxOrigin.ContainsKey(x.Channel) || x.Activity==VocalActivity.Unknown) ||
           cues.Select(x=>x.Activity).Distinct().Count()!=1)
        {
            proposedFx.Clear();LiftStatus+=" • giữ FX chung";return;
        }
        bool speech=cues[0].Activity==VocalActivity.Speech || last[channel].Source.Kind==Instrument.Speech;
        var source=last[channel];
        ct.ThrowIfCancellationRequested();
        using var hold=Guard();
        foreach(bool echo in new[]{false,true})
        {
            double? target=echo?(speech?null:recipe.DelayMs):speech?700:roomKnown?recipe.Seconds*1000:null;
            var from=currentFx[echo];
            var options=marks.Where(x=>x.Delay==echo).OrderBy(x=>x.Ms).ToArray();
            if(target is not >0 || echo && Math.Abs(options.MinBy(x=>Math.Abs(x.Ms-target.Value))!.Ms-target.Value)>target*.08)
            {
                proposedFx.Remove(echo);continue;
            }
            var best=options.MinBy(x=>Math.Abs(x.Ms-target.Value))!;
            int direction=Math.Sign(best.Ms-from.Ms);
            if(direction==0 || Math.Abs(target.Value-from.Ms)<(echo?20:100))
            {proposedFx.Remove(echo);continue;}
            var to=options[Array.IndexOf(options,from)+direction];
            if(proposedFx.GetValueOrDefault(echo)!=best){proposedFx[echo]=best;continue;}
            if(Math.Abs(to.Ms-from.Ms)>(echo?100:300) || changed.Count(x=>x.Shared?.From.Delay==echo)>=16)
            {LiftStatus+=" • giữ do giới hạn bước FX";continue;}
            var edit=new SharedEdit(from,to);
            edit.Validate();
            var c=source with{Shared=edit,FxReason=null};
            await Check(c,ct);
            if(await wire.Read(from.Key,false,ct)!=from.Raw)throw new IOException("FX đã đổi bên ngoài. Dừng ghi.");
            guard();ct.ThrowIfCancellationRequested();
            changed.Add(c);Save();
            await Set(c,from.Key,from.Raw,to.Raw,ct);
            if(await wire.Read(from.Key,false,ct)!=to.Raw)throw new IOException("FX chưa về đúng mốc.");
            changed[^1]=changed[^1] with{Verified=true};
            currentFx[echo]=to;proposedFx.Remove(echo);
            LiftStatus+=" • "+c.Display;
        }
    }
}
