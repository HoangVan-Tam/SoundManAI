using AutoEQ.Application;
namespace AutoEQ.Audio;

public sealed record StageInput(int Mic,int Usb,int Bus,string Name)
{
    public string Destination=>Bus==0?$"EQ mic {Mic:00}":$"Bus {Bus}";
    public string Label=>$"Mic {Mic:00} • {Name} • USB {Usb:00}";
}
public sealed record StageTest(int Index,double[] Levels,double Noise,double Peak,MicCheckResult Check)
{
    public string Advice=>Check.Strongest!=Index || Check.Margin<6 || Check.Rise<12 || Check.Level< -55?
        "Kiểm tra cổng và tiếng nền trước khi chỉnh gain":
        Peak>=-6?"Ít khoảng dự phòng • kiểm tra gain đầu vào":
        Noise> -50?"Nền cao • kiểm tra tiếng lọt và môi trường":
        Peak< -30?"Đỉnh nhỏ • kiểm tra khoảng cách tới mic":"Giữ mức và nghe thử";
    public double Relative(int port)=>Levels[port]-Levels[Index];
}
public sealed class StageProbe(int count,int selected)
{
    private readonly MicCheck check=new(count,selected);
    private readonly List<double[]> frames=[];
    private double peak=-120;
    public void Add(double[] rms,double max)
    {
        if(!double.IsFinite(max) || max>=-3)throw new IOException("Đỉnh quá cao hoặc không hợp lệ.");
        check.Add(rms);
        if(check.Count>20)peak=Math.Max(peak,max);
        frames.Add(rms.ToArray());
    }
    public StageTest Finish()
    {
        var result=check.Finish();
        var levels=Enumerable.Range(0,count).Select(i=>frames.Skip(20).Select(f=>f[i]).OrderDescending().ElementAt(9)).ToArray();
        return new(selected,levels,frames.Take(20).Select(f=>f[selected]).Order().ElementAt(10),peak,result);
    }
}
public sealed record StagePoint(int Second,double[] Peak,double[] Rms);
public sealed record StageEvent(int Second,string Kind,string Message)
{
    public override string ToString()=>$"{TimeSpan.FromSeconds(Second):hh\\:mm\\:ss}   {Kind}   •   {Message}";
}
public sealed class StageSession
{
    public string Title {get;init;}="";
    public string Source {get;init;}="";
    public StageInput[] Inputs {get;init;}=[];
    public DateTimeOffset Started {get;init;}=DateTimeOffset.Now;
    public List<StageTest> Tests {get;init;}=[];
    public List<StagePoint> Points {get;init;}=[];
    public List<StageEvent> Events {get;init;}=[];
    public void Validate()
    {
        if(string.IsNullOrWhiteSpace(Title)||Title.Length>60||Inputs.Length is <2 or >16 ||
           Inputs.Any(i=>string.IsNullOrWhiteSpace(i.Name)||i.Name.Length>40 ||i.Mic is <1 or >16 ||i.Usb is <1 or >18 ||i.Bus is <0 or >6))
            throw new IOException("Nhập tên buổi, tên từng mic và chọn 2–16 đường hợp lệ.");
        if(Inputs.DistinctBy(x=>x.Usb).Count()!=Inputs.Length || Inputs.DistinctBy(x=>x.Mic).Count()!=Inputs.Length)
            throw new IOException("Trùng kênh mic hoặc USB. Kiểm tra lại từng dòng.");
        if(Tests.Any(t=>t.Index<0 || t.Index>=Inputs.Length || t.Levels.Length!=Inputs.Length || t.Check.Strongest<0 || t.Check.Strongest>=Inputs.Length) ||
           Points.Any(p=>p.Peak.Length!=Inputs.Length || p.Rms.Length!=Inputs.Length))throw new IOException("Hồ sơ không khớp số mic.");
    }
    public string Audit()
    {
        Validate();
        var notes=Inputs.GroupBy(i=>i.Bus).Where(g=>g.Key>0 && g.Count()>1)
            .Select(g=>$"Bus {g.Key} dùng chung cho {g.Count()} mic").ToList();
        if(Inputs.Any(i=>i.Bus==1))notes.Add("Bus 1 có thể đang cấp Sub");
        if(Inputs.DistinctBy(i=>i.Name.Trim().ToUpperInvariant()).Count()!=Inputs.Length)notes.Add("Có tên trùng nhau");
        return $"{Inputs.Length} mic • không trùng USB. "+(notes.Count==0?"Đối chiếu dây và đường monitor thực tế.":string.Join(" • ",notes));
    }
}
public sealed class StageWatch
{
    private readonly StageSession session;
    private readonly FeedbackArray detector;
    private readonly int[] quiet;
    private readonly bool[] high;
    private readonly double[] peaks,power;
    private int frames;
    public int Seconds=>frames/20;
    public StageWatch(StageSession session)
    {
        session.Validate();
        this.session=session;
        int n=session.Inputs.Length;
        detector=new(n);
        quiet=new int[n];high=new bool[n];
        peaks=Enumerable.Repeat(-120d,n).ToArray();power=new double[n];
    }
    public void Note(string message)
    {
        if(string.IsNullOrWhiteSpace(message))throw new ArgumentException("Nhập nội dung đánh dấu.");
        session.Events.Add(new(Seconds,"Ghi chú",message.Trim()));
    }
    public void Add(MeterReading[] readings)
    {
        var result=detector.Observe(readings);
        for(int i=0;i<result.Length;i++)
        {
            void Alert(string title,string message)=>session.Events.Add(new(Seconds,title,session.Inputs[i].Label+" • "+message));
            var r=result[i];
            if(r.Peak>=-6 && !high[i]){Alert("Đỉnh cao",$"{r.Peak:F1} dBFS");high[i]=true;}
            if(r.Peak< -12)high[i]=false;
            quiet[i]=readings[i].Rms< -75?quiet[i]+1:0;
            if(quiet[i]==100)Alert("Tín hiệu nhỏ","Dưới −75 dBFS trong 5 giây • kiểm tra nếu mic đang dùng");
            if(r.Trigger)Alert("Nghi hú",$"{r.Reading.Hz:F0} Hz • hạ đường gây hú tại bàn ngay");
            peaks[i]=Math.Max(peaks[i],r.Peak);
            power[i]+=Math.Pow(10,readings[i].Rms/10);
        }
        if(++frames%20==0)Snapshot(20);
    }
    private void Snapshot(int n)
    {
        session.Points.Add(new((frames-1)/20,peaks.ToArray(),power.Select(x=>10*Math.Log10(Math.Max(1e-12,x/n))).ToArray()));
        Array.Fill(peaks,-120);Array.Clear(power);
    }
    public void Finish(){if(frames%20!=0)Snapshot(frames%20);}
}
