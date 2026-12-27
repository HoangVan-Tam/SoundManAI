using AutoEQ.Domain;
using AutoEQ.Application;
namespace AutoEQ.Audio;

public sealed record RoomAlarm(Dictionary<int,double> Hits,string Message,long Time,bool Resume=false,Dictionary<int,double>? More=null,ToneEvidence[]? Evidence=null);
public sealed class RoomWatch
{
    private readonly int[] ports;
    private readonly int microphones;
    private readonly FeedbackArray? array;
    private readonly AntiFeedback[] single;
    private readonly SpectrumAnalyzer[] analyzers;
    private readonly float[][] blocks;
    private int pos;
    private bool held;
    private readonly MultiWatch? multi;
    public ToneEvidence[] Live=>multi?.Live??[];
    public bool Adaptive=>multi!=null;
    public RoomWatch(int[] mics,int[] buses,int main=0,int rta=0,Func<int,double,bool>? known=null)
    {
        ports=[..mics,..buses];
        if(ports.Length>0 && (main!=0 || rta!=0)){ports=[..ports,main,rta];multi=new(ports,mics.Length,known);}
        if(ports.Length==0 || ports.Distinct().Count()!=ports.Length || ports.Any(p=>p is <1 or >18))
            throw new IOException("Kiểm tra cổng nghe chống hú.");
        microphones=mics.Length;
        if(microphones>1)array=new FeedbackArray(microphones);
        single=ports.Select(_=>new AntiFeedback()).ToArray();
        analyzers=ports.Select(_=>new SpectrumAnalyzer(4096,0,0)).ToArray();
        blocks=ports.Select(_=>new float[2400]).ToArray();
    }
    public RoomAlarm? Observe(MeterReading[] frames)
    {
        if(frames.Length!=ports.Length)throw new IOException("Thiếu dữ liệu chống hú.");
        if(multi!=null)return multi.Observe(frames);
        var evidence=array?.Observe(frames[..microphones]);
        var hits=new Dictionary<int,double>();
        bool rising=false;
        for(int i=0;i<ports.Length;i++)
        {
            double? hz;
            if(evidence!=null && i<microphones)
            {
                var e=evidence[i];rising|=e.Reading.State==FeedbackState.Rising;
                hz=e.Trigger?e.Reading.Hz:null;
            }
            else
            {
                hz=single[i].Observe(frames[i],1);
                rising|=single[i].Current.State==FeedbackState.Rising;
            }
            if(hz.HasValue)hits.Add(ports[i],hz.Value);
        }
        if(hits.Count==0 && (!rising || held))return null;
        held=true;
        return new(hits,hits.Count==0?"Nghi hú • chờ xác nhận, chưa cắt":"Đỉnh tăng liên tục",Environment.TickCount64);
    }
    public void Feed(ReadOnlySpan<float> data,Action<RoomAlarm> alarm)
    {
        for(int n=0;n<data.Length;n+=18)
        {
            for(int i=0;i<ports.Length;i++)
            {
                float x=data[n+ports[i]-1];
                if(!float.IsFinite(x) || Math.Abs(x)>=.70794578)throw new IOException("Đường chống hú quá tải hoặc mất mẫu.");
                blocks[i][pos]=x;
            }
            if(++pos<2400)continue;
            pos=0;
            var frames=new MeterReading[ports.Length];
            for(int i=0;i<ports.Length;i++)
            {
                double peak=1e-6,power=0;
                foreach(double x in blocks[i]){peak=Math.Max(peak,Math.Abs(x));power+=x*x;}
                analyzers[i].Add(blocks[i]);
                frames[i]=new([20*Math.Log10(peak)],10*Math.Log10(Math.Max(power/2400,1e-12)),0,0,0,analyzers[i].Snapshot()){Frames=2400};
            }
            if(Observe(frames) is {} hit)alarm(hit);
        }
    }
}
