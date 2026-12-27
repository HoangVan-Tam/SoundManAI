using AutoEQ.Application;
using AutoEQ.Domain;
namespace AutoEQ.Audio;

public sealed class InstrumentScan
{
    public const int Blocks=120;
    private readonly List<double> levels=[];
    private readonly double[] power=new double[2049];
    private readonly FeedbackDetector detector=new();
    private double peak=-120;
    private int count,attacks;
    private double prior=-120;
    public void Add(MeterReading f)
    {
        AntiFeedback.Validate(f,1);
        if(detector.Add(f,1).State==FeedbackState.Rising)throw new IOException("Nghi hú • hạ đường gây hú tại bàn ngay.");
        count++;
        peak=Math.Max(peak,f.Peaks[0]);
        if(f.Rms>prior+9 && f.Rms> -50)attacks++;
        prior=f.Rms;
        if(f.Rms< -55 || f.Spectrum==null)return;
        if(f.Spectrum.Db.Length!=power.Length || Math.Abs(f.Spectrum.BinHz-48000d/4096)>.001)
            throw new IOException("Sai phổ phân tích 48 kHz.");
        levels.Add(f.Rms);
        for(int k=1;k<power.Length;k++)
        {
            double db=f.Spectrum.Db[k];
            if(!double.IsFinite(db))throw new IOException("Phổ không hợp lệ.");
            power[k]+=Math.Pow(10,db/10);
        }
    }
    public bool Active=>count>=Blocks && levels.Count>=20 && peak< -3 && Energy(40,15000)>1e-9;
    public double Level=>levels.Count==0?-120:levels.Order().ElementAt((int)(levels.Count*.7));
    public double Peak=>peak;
    private double Energy(double a,double b)
    {
        double sum=0;
        for(int i=1;i<power.Length;i++)
            if(i*48000d/4096>=a && i*48000d/4096<b)sum+=power[i];
        return sum;
    }
    public (Instrument Kind,string Reason) Guess()
    {
        if(!Active)return (Instrument.Unknown,"Thiếu tín hiệu");
        double total=Energy(40,15000),low=Energy(40,150)/total,high=Energy(5500,15000)/total,mid=Energy(150,900)/total;
        bool hit=attacks>=4 && (levels.Count<count*.75 || peak-Level>13);
        if(low>.55)return hit?(Instrument.Kick,"Xung trầm"):(Instrument.Bass,"Trầm kéo dài");
        if(high>.5)return (Instrument.Cymbals,"Dải cao trội");
        if(hit && high>.08)return (Instrument.Snare,"Xung rộng");
        if(mid>.43 && low<.18 && high<.12 && Energy(1000,4000)/total>.08)return (Instrument.Lead,"Dải giọng • kiểm tra");
        if(high>.14 && mid>.25 && attacks>=3)return (Instrument.Acoustic,"Gảy sáng");
        if(low<.1 && Energy(1000,4000)/total>.55)return (Instrument.Electric,"Trung cao trội");
        if(low>.12 && mid>.18 && high>.05 && levels.Count>=count*.85)return (Instrument.Keys,"Phổ rộng • kiểm tra");
        return (Instrument.Unknown,"Chọn loại tay");
    }
    public BandSource Source(int channel,Instrument kind)
    {
        if(!Active || kind==Instrument.Unknown)throw new IOException("Chưa đủ tín hiệu hoặc chưa chọn nhạc cụ.");
        double hz=kind.Tone().Hz;
        double Density(double a,double b)=>Energy(a,b)/(b-a);
        var excess=10*Math.Log10((Density(hz*.8,hz*1.25)+1e-14)/
            (.5*(Density(hz*.5,hz*.8)+Density(hz*1.25,hz*1.8))+1e-14));
        if(Energy(hz*.8,hz*1.25)<Energy(40,15000)*.025)excess=0;
        return new(channel,kind,Level,peak,excess);
    }
    // Synthetic meter features, no audio is generated or played.
    public static InstrumentScan Example(int number)
    {
        var scan=new InstrumentScan();
        if(number>8 && number!=17)return scan;
        double[] bands=number switch
        {
            1=>[3,58,27,3],2=>[3,56,25,2],3=>[80,10,6,4],4=>[4,30,42,24],5=>[77,18,4,1],
            6=>[5,34,36,25],7=>[3,15,75,7],8=>[2,6,18,74],_=>[23,30,31,16]
        };
        var levels=new double[2049];double[] edges=[40,150,900,5500,15000];
        for(int i=0;i<levels.Length;i++)
        {
            double hz=i*48000d/4096;
            int b=Array.FindIndex(edges,x=>x>hz)-1;
            levels[i]=b<0?-120:10*Math.Log10(bands[b]/(edges[b+1]-edges[b]))-35;
            if(number is 1 or 2 or 3 or 5 && hz>240 && hz<370)levels[i]+=6;
        }
        for(int i=0;i<Blocks;i++)
        {
            bool quiet=number is 3 or 4 && i%15>6;
            double rms=quiet?-70:-27+(number*3%10)-(number==6 && i%25==0?11:0);
            scan.Add(new MeterReading([rms+8],rms,0,0,0,new Spectrum(48000d/4096,levels,[])){Frames=2400});
        }
        return scan;
    }
}

public sealed partial class CoreAudioCapture
{
    public async Task<InstrumentScan[]> ScanBand(UsbDevice usb,int[] ports,CancellationToken token)
    {
        var scans=ports.Select(_=>new InstrumentScan()).ToArray();
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(token);
        int count=0;
        try
        {
            await ListenArrayAsync(usb,ports,frames=>{
                for(int i=0;i<scans.Length;i++)scans[i].Add(frames[i]);
                if(++count>=InstrumentScan.Blocks)stop.Cancel();
            },stop.Token);
        }
        catch(OperationCanceledException) when(count>=InstrumentScan.Blocks && !token.IsCancellationRequested){}
        token.ThrowIfCancellationRequested();
        return scans;
    }
}
