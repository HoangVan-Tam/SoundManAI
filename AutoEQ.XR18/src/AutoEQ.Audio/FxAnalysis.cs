using AutoEQ.Domain;
namespace AutoEQ.Audio;

public static class FxAnalysis
{
    public static string Part(RoomRow row,RoomRow[] rows)
    {
        if(row.EndsQuiet || row.Source.Level< -50)return "Ngắt câu";
        if(row.Source.Kind==Instrument.Speech || Classify(row)==VocalActivity.Speech)return "MC";
        if(Classify(row)!=VocalActivity.Singing)return "Chưa rõ";
        var singing=rows.Where(r=>!r.EndsQuiet && r.Source.Kind is Instrument.Lead or Instrument.Backing &&
            Classify(r)==VocalActivity.Singing).OrderByDescending(r=>r.Source.Level).ToArray();
        if(singing.Length>=2 && singing[0].Source.Level-singing[1].Source.Level<=3 &&
            singing.Take(2).Contains(row))return "Song ca";
        return row.Source.Kind==Instrument.Backing?"Hát bè":"Hát chính";
    }

    public static FxCue Expression(RoomRow row,VocalActivity activity,double target,double bpm)
    {
        bool pause=row.EndsQuiet || row.Source.Level< -50;
        double cut=pause?6:activity==VocalActivity.Singing?
            (row.Source.Peak-row.Source.Level>=14?3:bpm>=125?1:0):0;
        return new(row.Source.Channel,pause?VocalActivity.Unknown:activity,target){Pause=pause,SendCut=cut};
    }

    public static VocalActivity Classify(RoomRow row)
    {
        if(!double.IsFinite(row.Source.Level) || row.Source.Level< -50 || row.Vote.Score<.35 || !double.IsFinite(row.Vote.Score))return VocalActivity.Unknown;
        return row.Vote.Kind switch
        {
            Instrument.Lead or Instrument.Backing=>VocalActivity.Singing,
            Instrument.Speech=>VocalActivity.Speech,
            _=>VocalActivity.Unknown
        };
    }
    // 10 ms envelopes. Only estimate a decay when the direct reference drops and stays quiet.
    public static FxAcoustics Analyze(float[] data,RoomRoute route)
    {
        route.Validate();
        if(data.Length!=RoomFusion.Frames*18)throw new IOException("Cần đủ bốn giây.");
        double[] Envelope(int usb)
        {
            var db=new double[400];
            for(int i=0;i<400;i++)
            {
                double sum=0;
                for(int j=0;j<480;j++)
                {
                    var sample=data[(480*i+j)*18+usb-1];
                    if(!float.IsFinite(sample))throw new IOException("Mẫu không hợp lệ.");
                    sum+=sample*sample;
                }
                db[i]=10*Math.Log10(Math.Max(1e-12,sum/480));
            }
            return db;
        }
        var main=Envelope(route.Mix);var room=Envelope(route.Mic);
        double[] pulse=new double[400];
        for(int i=2;i<400;i++)if(main[i]>-50)pulse[i]=Math.Clamp(main[i]-main[i-2]-2,0,20);
        double score=0;int lag=0;
        for(int l=34;l<=100;l++)
        {
            double xy=0,xx=0,yy=0;int matches=0;
            for(int i=l;i<400;i++)
            {
                double a=pulse[i],b=pulse[i-l];xy+=a*b;xx+=a*a;yy+=b*b;
                if(a*b>9)matches++;
            }
            double r=xy/Math.Sqrt(xx*yy+1e-12);
            if(matches>=4 && r>score+.025){score=r;lag=l;}
        }
        var tails=new List<double>();
        int delay=(int)Math.Round(route.Delay/10d);
        for(int i=5;i<397-delay;i++)
        {
            int start=i+delay;
            if(main[i-1]<-45 || main[i]>main[i-1]-15 || room[start-1]<-50)continue;
            for(int j=0;j<100 && start+j+1<400;j++)
            {
                if(main[i+j]>main[i-1]-12)break;
                if(room[start+j]<=room[start-1]-15 && room[start+j+1]<=room[start-1]-15)
                {
                    tails.Add(j*.01);break;
                }
            }
        }
        return new(score>=.48?6000d/lag:0,tails.Count>0?tails.Order().ElementAt(tails.Count/2):null);
    }
}
