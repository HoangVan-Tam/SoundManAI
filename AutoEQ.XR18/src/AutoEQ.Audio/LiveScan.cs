using AutoEQ.Domain;

namespace AutoEQ.Audio;

// USB channels are independent direct outs. Never classify Main, RTA or a monitor as an instrument.
public static class LiveScan
{
    public static int[] Candidates(int[] enabled,int rta,int main,int[] buses)
    {
        int[] reserved=[rta,main,..buses];
        if(reserved.Any(p=>p is <1 or >18) || reserved.Distinct().Count()!=reserved.Length ||
           enabled.Any(p=>p is <1 or >16) || enabled.Distinct().Count()!=enabled.Length)
            throw new IOException("Kiểm tra cổng USB • RTA, Main và từng Monitor phải tách riêng.");
        var result=enabled.Except(reserved).Order().ToArray();
        if(result.Length==0)throw new IOException("Chưa chọn kênh USB nguồn riêng.");
        return result;
    }

    public static SoloResult[] Read(float[] data,int[] channels,Func<float[],InstrumentVote> predict,CancellationToken ct)
    {
        var levels=Soundcheck.Levels(data);
        var results=new List<SoloResult>();
        foreach(int n in channels)
        {
            ct.ThrowIfCancellationRequested();
            var level=levels[n-1];
            if(level.Peak> -12)throw new IOException($"CH {n:00} • {level.Gain}. Chưa ghi mixer.");
            if(!level.Active)continue;
            var mono=new float[RoomFusion.Frames];
            for(int i=0;i<mono.Length;i++)mono[i]=data[i*18+n-1];
            var vote=predict(mono);
            results.Add(new(level,vote,vote.Kind));
        }
        return results.ToArray();
    }

    public static SoloResult[] Confirm(SoloResult[] first,SoloResult[] second,Instrument[] roles)
    {
        if(roles.Length!=16)throw new IOException("Thiếu vai trò kênh.");
        var matches=new List<SoloResult>();
        foreach(var row in second.OrderBy(r=>r.Meter.Usb))
        {
            int n=row.Meter.Usb;
            var previous=first.SingleOrDefault(x=>x.Meter.Usb==n);
            if(previous==null || !previous.Meter.Active || !row.Meter.Active ||
                !(previous.Meter.Peak<=-12 && row.Meter.Peak<=-12))continue;
            var role=roles[n-1];
            if(role==Instrument.Unknown)
            {
                if(previous.Vote.Kind!=row.Vote.Kind || row.Vote.Kind==Instrument.Unknown ||
                    previous.Vote.Score is not (>=.35 and <=1) || row.Vote.Score is not (>=.35 and <=1))continue;
                role=row.Vote.Kind;
            }
            matches.Add(row with{Role=role});
        }
        // YAMNet reports singing, not who is the lead. Prefer explicit roles, then the strongest singer.
        bool explicitLead=matches.Any(r=>roles[r.Meter.Usb-1]==Instrument.Lead);
        int lead=explicitLead?0:matches.Where(r=>r.Role==Instrument.Lead).OrderByDescending(r=>r.Meter.Level)
            .Select(r=>r.Meter.Usb).FirstOrDefault();
        return matches.Select(r=>r.Role==Instrument.Lead && r.Meter.Usb!=lead && roles[r.Meter.Usb-1]==Instrument.Unknown
            ?r with{Role=Instrument.Backing}:r).ToArray();
    }
}
