namespace AutoEQ.Audio;

public enum GainState { Waiting,Invalid,Quiet,Low,Good,Hot,Overload,FullScale }

public readonly record struct GainReading(double Peak,double Rms,GainState State,int Delta)
{
    public bool Warning=>State is GainState.Hot or GainState.Overload or GainState.FullScale or GainState.Invalid;
    public static GainReading Evaluate(double peak,double rms,long frames)
    {
        if(frames<=0)return new(-120,-120,GainState.Waiting,0);
        if(!double.IsFinite(peak) || !double.IsFinite(rms))return new(-120,-120,GainState.Invalid,0);
        // Reserve 3 dB beyond the live -12 dBFS guard. Never recommend a lift from a transient.
        if(peak> -12)
        {
            var state=peak>=-.01?GainState.FullScale:peak>=-3?GainState.Overload:GainState.Hot;
            return new(peak,rms,state,-(int)Math.Ceiling(peak+15));
        }
        if(frames<RoomFusion.Frames)return new(peak,rms,GainState.Waiting,0);
        if(rms< -55 || peak< -45)return new(peak,rms,GainState.Quiet,0);
        if(peak< -24)return new(peak,rms,GainState.Low,Math.Min(6,(int)Math.Floor(-21-peak)));
        return new(peak,rms,GainState.Good,0);
    }
    public string Label=>State switch
    {
        GainState.Invalid=>"Lỗi mẫu",
        GainState.FullScale=>"Sát 0 dBFS",
        GainState.Overload=>"Quá tải",
        GainState.Hot=>$"Giảm {-Delta} dB",
        GainState.Quiet=>"Tín hiệu yếu",
        GainState.Low=>$"Thử +{Delta} dB",
        GainState.Good=>"Giữ Gain",
        _=>"Chờ đo"
    };
    public string Advice=>State switch
    {
        GainState.Invalid=>"Mẫu không hợp lệ. Kiểm tra nguồn rồi đo lại.",
        GainState.Waiting=>"Đo ít nhất 4 giây ở đoạn lớn nhất.",
        GainState.Quiet=>"Chưa đủ tín hiệu. Kiểm tra nguồn và dây trước khi tăng Gain.",
        GainState.Low=>$"Nếu đã chơi đoạn lớn nhất, thử tăng Gain {Delta} dB rồi đo lại.",
        GainState.Good=>"Giữ Gain • còn dự phòng.",
        _=>(State==GainState.FullScale?"Có thể đã vỡ tiếng. ":State==GainState.Overload?"Quá tải. ":"")+
            $"Giảm Gain khoảng {-Delta} dB rồi đo lại."
    };
}

// Held peaks are collected on the producer, not sampled by the slower UI timer.
public sealed class GainMonitor
{
    public volatile string FeedbackHint="";
    readonly object gate=new();
    readonly MaskingDetector masking=new();
    public MaskingRisk? Masking {get{lock(gate)return masking.Risk;}}
    readonly double[] maxima=new double[16],energy=new double[16];
    readonly long[] counts=new long[16];
    double mainPeak=-120;
    public void Reset()
    {
        lock(gate){FeedbackHint="";masking.Reset();Array.Clear(maxima);Array.Clear(energy);Array.Clear(counts);mainPeak=-120;}
    }
    public void Add(ReadOnlySpan<float> data,int channels,int[]? sources=null)
    {
        if(channels is <1 or >18 || data.Length%channels!=0)throw new ArgumentException("Sai số kênh.");
        int frames=data.Length/channels;
        Span<double> peak=stackalloc double[16],power=stackalloc double[16];
        peak.Clear();power.Clear();
        int size=sources?.Length??Math.Min(channels,16);
        for(int k=0;k<size;k++)
        {
            int i=sources==null?k:sources[k]-1;
            if(i<0 || i>=Math.Min(channels,16))throw new ArgumentOutOfRangeException(nameof(sources));
            double high=0,sum=0;
            for(int j=i;j<data.Length;j+=channels)
            {
                double x=data[j];
                high=Math.Max(high,Math.Abs(x));
                sum+=x*x;
            }
            peak[i]=high;
            power[i]=sum;
        }
        lock(gate)
        {
            masking.Add(data,channels,sources);
            for(int k=0;k<size;k++)
            {
                int i=sources==null?k:sources[k]-1;
                maxima[i]=Math.Max(maxima[i],peak[i]);
                energy[i]+=power[i];
                counts[i]+=frames;
            }
        }
    }
    public void Observe(CheckLevel level)
    {
        int i=level.Usb-1;
        if(i is <0 or >15)throw new ArgumentOutOfRangeException(nameof(level));
        lock(gate)
        {
            maxima[i]=Math.Max(maxima[i],Math.Pow(10,level.Peak/20));
            energy[i]+=RoomFusion.Frames*Math.Pow(10,level.Level/10);
            counts[i]+=RoomFusion.Frames;
        }
    }
    public void ObserveMain(double db)
    {
        lock(gate)mainPeak=Math.Max(mainPeak,db);
    }
    public double Snapshot(Span<GainReading> results)
    {
        lock(gate)
        {
            for(int i=0;i<16;i++)
                results[i]=GainReading.Evaluate(20*Math.Log10(Math.Max(1e-6,maxima[i])),
                    10*Math.Log10(Math.Max(1e-12,energy[i]/Math.Max(1,counts[i]))),counts[i]);
            return mainPeak;
        }
    }
}
