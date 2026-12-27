using AutoEQ.Application;

namespace AutoEQ.Audio;

public sealed record MicEvidence(FeedbackReading Reading,double Peak,double Margin,bool Ambiguous,bool Trigger);

public sealed class FeedbackArray
{
    private readonly AntiFeedback[] trackers;
    private readonly int[] lead;
    private readonly Spectrum?[] last;
    public FeedbackArray(int count)
    {
        if(count is <2 or >16) throw new ArgumentOutOfRangeException(nameof(count));
        trackers=Enumerable.Range(0,count).Select(_=>new AntiFeedback()).ToArray();
        lead=new int[count];
        last=new Spectrum?[count];
    }

    // One aligned meter block per microphone. Compare the same spectral neighbourhood,
    // even if a competing microphone has a different dominant peak.
    public MicEvidence[] Observe(MeterReading[] frames)
    {
        if(frames.Length!=trackers.Length || frames.Any(f=>f.Frames!=frames[0].Frames))
            throw new IOException("Khung mic không đồng bộ.");
        foreach(var frame in frames) AntiFeedback.Validate(frame,1);
        var evidence=new MicEvidence[frames.Length];
        for(int i=0;i<frames.Length;i++)
        {
            var f=frames[i];
            var t=trackers[i];
            t.Observe(f,1);
            var r=t.Current;
            bool rising=t.Confirmations>0;
            double margin=0;
            if(rising && frames.All(v=>v.Spectrum is {BinHz:>0}))
            {
                double Local(Spectrum s)
                {
                    int k=(int)Math.Round(r.Hz/s.BinHz);
                    int w=Math.Max(1,(int)Math.Ceiling(.004*r.Hz/s.BinHz));
                    if(k<w || k+w>=s.Db.Length) throw new IOException("Phổ mic thiếu dữ liệu.");
                    return s.Db.Skip(k-w).Take(2*w+1).Max();
                }
                margin=Local(f.Spectrum!)-frames.Where((_,j)=>j!=i).Max(v=>Local(v.Spectrum!));
                if(!double.IsFinite(margin)) throw new IOException("Mức so sánh không hợp lệ.");
            }
            bool unclear=rising && margin<6;
            if(!rising || unclear || t.Confirmations==1) lead[i]=0;
            bool fresh=!ReferenceEquals(last[i],f.Spectrum);
            last[i]=f.Spectrum;
            bool trigger=fresh && rising && !unclear && ++lead[i]==3;
            evidence[i]=new(r,f.Peaks[0],margin,unclear,trigger);
        }
        return evidence;
    }
}

public sealed partial class CoreAudioCapture
{
    public Task ListenArrayAsync(UsbDevice device,int[] ports,Action<MeterReading[]> report,CancellationToken token)
    {
        Check(device);
        if(!IsXr18(device) || ports.Length is <1 or >18 || ports.Distinct().Count()!=ports.Length ||
            ports.Any(p=>p is <1 or >18)) throw new IOException("Chọn XR18 và các cổng USB riêng biệt.");
        var analyzers=ports.Select(_=>new SpectrumAnalyzer(4096,0,0)).ToArray();
        const int size=2400;
        var blocks=ports.Select(_=>new float[size]).ToArray();
        int filled=0;
        return ReadInput(device,(samples,count)=>{
            for(int n=0;n<count;n++)
            {
                for(int j=0;j<ports.Length;j++)
                {
                    var x=samples[n*18+ports[j]-1];
                    if(!float.IsFinite(x) || Math.Abs(x)>=.70794578)
                        throw new IOException($"USB {ports[j]} lỗi hoặc đạt −3 dBFS. Đã dừng.");
                    blocks[j][filled]=x;
                }
                if(++filled!=size) continue;
                filled=0;
                var frames=new MeterReading[ports.Length];
                for(int j=0;j<ports.Length;j++)
                {
                    var b=blocks[j];
                    analyzers[j].Add(b);
                    double peak=0,power=0;
                    foreach(double x in b){peak=Math.Max(peak,Math.Abs(x));power+=x*x;}
                    frames[j]=new([20*Math.Log10(Math.Max(peak,1e-6))],
                        10*Math.Log10(Math.Max(power/size,1e-12)),0,0,0,analyzers[j].Snapshot()){Frames=size};
                }
                report(frames);
            }
        },token);
    }
}
