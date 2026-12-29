using AutoEQ.Domain;
using System.Text.Json;

namespace AutoEQ.XR18;

public sealed record MixScope(string Band,string Venue,string Artist,string Style,string Origin);
public sealed record MixSignal(Instrument Role,double Level,double Peak,double Excess,int Points,double Vote,double? Room,double? Balance=null);
public sealed record MixTaste(double Warmth=0,double Vocal=0,double Bass=0,double Space=0,double Soft=0,double Effects=0);
public sealed record ExpertMove(DateTimeOffset Time,int Index,double From,double To);
public sealed record ExpertTake(Guid Id,DateTimeOffset At,MixScope Scope,int Channel,MixSignal Signal,
    double[] Before,double[] After,MixTaste Taste,double Error)
{
    public ExpertMove[] Moves {get;init;}=[];
    public double BaselineError {get;init;}
}
public sealed record MixAdvice(double[] Values,int Confidence,int Examples,string Reason);

// Values are dB: fader, four EQ gains, compressor and gate thresholds, four sends.
// EQ centre frequencies travel with the gains. -90 represents a closed send/fader.
public static class ExpertMix
{
    public static readonly string[] Labels=["Fader","EQ 1","EQ 2","EQ 3","EQ 4","Nén","Gate","FX 1","FX 2","FX 3","FX 4"];
    public static double Db(float v)=>v==0?-90:Math.Round(BandLevels.Db(v),2);
    public static Task<double[]> Observe(Mixer mixer,int channel,CancellationToken token)=>Observe(mixer,channel,token,10024);
    internal static async Task<double[]> Observe(Mixer mixer,int channel,CancellationToken token,int port)
    {
        if(channel is <1 or >16)throw new ArgumentOutOfRangeException(nameof(channel));
        var reader=new EqWire(mixer,new EqProtocol(SpeakerPath.MainLR),port);
        await reader.Identify(token);
        async Task<float> Read(string suffix)
        {
            string path=$"/ch/{channel:00}/"+suffix;
            return SyncParameter.Find(path)!.Decode((await reader.Query(path,token)).Values);
        }
        var x=new double[15];
        x[0]=Db(await Read("mix/fader"));
        for(int i=1;i<=4;i++)
        {
            x[i]=Math.Round(30*await Read($"eq/{i}/g")-15,2);
            x[i+10]=20*Math.Pow(1000,await Read($"eq/{i}/f"));
            x[i+6]=Db(await Read($"mix/{6+i:00}/level"));
        }
        x[5]=Math.Round((await Read("dyn/thr")-1)*60,2);
        x[6]=Math.Round((await Read("gate/thr")-1)*80,2);
        return x;
    }

    static bool Valid(double[]? x)=>x is {Length:15} && x.All(double.IsFinite)
        && x[0] is >=-90 and <=10 && x[5] is >=-60 and <=0 && x[6] is >=-80 and <=0
        && x[1..5].All(v=>Math.Abs(v)<=15) && x[7..11].All(v=>v is >=-90 and <=10)
        && x[11..].All(v=>v is >=20 and <=20000);
    static bool Valid(MixSignal s)=>s!=null && Enum.IsDefined(s.Role) && double.IsFinite(s.Level)
        && double.IsFinite(s.Peak) && double.IsFinite(s.Excess) && double.IsFinite(s.Vote)
        && (s.Balance==null || double.IsFinite(s.Balance.Value))
        && (s.Room==null || double.IsFinite(s.Room.Value));
    public static IEnumerable<ExpertMove> Changes(double[] before,double[] after,DateTimeOffset time)
    {
        for(int i=0;i<11;i++)
            if(Math.Abs(before[i]-after[i])>=.05)yield return new(time,i,before[i],after[i]);
    }
    public static bool Changed(double[] a,double[] b)=>Enumerable.Range(0,11).Any(i=>Math.Abs(a[i]-b[i])>=.05);
    public static double Error(double[] prediction,double[] actual)=>
        Enumerable.Range(0,11).Average(i=>Math.Abs(prediction[i]-actual[i]));

    // Instance-based regression. No training on this session until explicit approval.
    public static MixAdvice Predict(IEnumerable<ExpertTake> library,MixScope scope,MixSignal s,double[] input,MixTaste taste)
    {
        if(!Valid(input)||!Valid(s))throw new InvalidDataException("Số đo không hợp lệ.");
        var output=input.ToArray();
        if(s.Role==Instrument.Unknown || s.Level< -55 || s.Peak>=-3)
            return new(output,0,0,"Giữ nguyên • chưa rõ nguồn, tín hiệu nhỏ hoặc gần quá tải.");
        double Distance(ExpertTake e)=>Math.Abs(e.Signal.Level-s.Level)/6+Math.Abs(e.Signal.Peak-s.Peak)/8+
            (s.Balance is double x && e.Signal.Balance is double y?Math.Abs(x-y)/6:0)+
            Math.Abs(e.Signal.Excess-s.Excess)/4+(s.Room is double a && e.Signal.Room is double b?Math.Abs(a-b)/8:0);
        var matches=library.Where(e=>e.Scope==scope && e.Signal.Role==s.Role)
            .Select(e=>(e,d:Distance(e))).Where(p=>p.d<=4).OrderBy(p=>p.d).ThenByDescending(p=>p.e.At).Take(8).ToArray();
        double support=matches.Sum(p=>1/(1+p.d));
        double confidence=100*(.35*Math.Clamp(s.Vote,0,1)+.2*Math.Clamp(s.Points/24d,0,1)+.45*support/(2+support));
        if(scope.Origin=="Mẫu")confidence=Math.Min(50,confidence);
        if(s.Vote<.2)confidence=Math.Min(35,confidence);
        double[] limits=[1.5,1,1,1,1,2,2,2,2,2,2];
        bool vocal=s.Role is Instrument.Lead or Instrument.Backing or Instrument.Speech;
        for(int i=0;i<11;i++)
        {
            if(input[i]<=-89 && (i==0 || i>=7))continue;
            double delta=i switch {
                0=>Math.Clamp((s.Balance is double balance?s.Role.Offset()-balance:-26+s.Role.Offset()-s.Level)*.15,-1,.5)+(vocal?taste.Vocal:0),
                5=>Math.Clamp((s.Peak-8-input[i])*.15,-1,1),
                6=>Math.Clamp((s.Level-24-input[i])*.1,-1,1),
                >=7=>taste.Effects+(i<=8?taste.Space:0),
                _=>0
            };
            if(i is >=1 and <=4)
            {
                double hz=input[i+10];
                delta=(hz<160?taste.Bass:hz<600?taste.Warmth:hz>=2000?-taste.Soft:0);
                if(s.Points>=8 && s.Excess>=3 && Math.Abs(Math.Log2(hz/s.Role.Tone().Hz))<.6)delta-=1;
            }
            double sum=0,weight=0;
            foreach(var (e,d) in matches)
            {
                if(Math.Abs(e.After[i]-e.Before[i])<.05 || (i is >=1 and <=4 &&
                    Math.Abs(Math.Log2(input[i+10]/e.After[i+10]))>.5))continue;
                double w=1/(1+d);
                sum+=w*Math.Clamp(e.After[i]-input[i],-limits[i],limits[i]);weight+=w;
            }
            delta=(delta+sum)/(1+weight);
            double ceiling=i is 5 or 6?0:i is >=1 and <=4?2:i>=7?-18:0;
            double floor=i==5?-60:i==6?-80:i is >=1 and <=4?-6:-90;
            output[i]=Math.Round(Math.Clamp(input[i]+Math.Clamp(delta,-limits[i],s.Peak> -12?0:limits[i]),
                Math.Min(input[i],floor),Math.Max(input[i],ceiling)),2);
        }
        return new(output,(int)Math.Round(confidence),matches.Length,
            $"{s.Role.Name()} • nguồn {s.Level:F1} dBFS • "+(s.Points>=8?$"phòng lệch {s.Excess:+0.0;-0.0;0} dB":"thiếu dữ liệu phòng")+
            (s.Balance is double diff?$" • so với các kênh khác {diff:+0.0;-0.0;0} dB":"")+
            $" • {matches.Length} phiên tương tự • chỉ gợi ý");
    }

    public static ExpertTake[] Load(string path)
    {
        if(!File.Exists(path))return [];
        var rows=JsonSerializer.Deserialize<ExpertTake[]>(File.ReadAllBytes(path));
        if(rows==null || rows.Any(e=>e==null || e.Scope==null || e.Taste==null || !Valid(e.Signal) || !Valid(e.Before) || !Valid(e.After)))
            throw new InvalidDataException("Thư viện không hợp lệ.");
        return rows;
    }
    public static void Approve(string path,ExpertTake take,bool approved)
    {
        if(!approved || take.Channel is <1 or >16 || !Valid(take.Signal) || take.Signal.Role==Instrument.Unknown ||
            take.Signal.Level< -55 || take.Signal.Peak>=-3 || !Valid(take.Before) || !Valid(take.After)
            || !Changed(take.Before,take.After))throw new InvalidDataException("Cần duyệt phiên có thay đổi và tín hiệu hợp lệ.");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var guard=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
        var rows=Load(path);
        if(rows.Any(e=>e.Id==take.Id))throw new InvalidOperationException("Phiên đã được học.");
        var tmp=path+".tmp";
        File.WriteAllBytes(tmp,JsonSerializer.SerializeToUtf8Bytes(rows.Append(take)));
        File.Move(tmp,path,true);
    }
}
