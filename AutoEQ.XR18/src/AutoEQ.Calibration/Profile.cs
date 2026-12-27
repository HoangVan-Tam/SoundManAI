using AutoEQ.Application;
using AutoEQ.Domain;
using AutoEQ.XR18;

namespace AutoEQ.Calibration;

public record Setup(UsbDevice Device, int Main, int Sub, int Dry, int Mic, int Reference,
    int Peak, CalibrationPoint[] Calibration, double Crossover, EqSettings MainEq, EqSettings SubEq)
{
    public Routing Route(SpeakerPath path) => new(path,path==SpeakerPath.SubBus1?Sub:Main,Reference,Mic,
        path==SpeakerPath.Combined?Sub:0,Dry);

    public void Validate()
    {
        MainEq.Validate();
        SubEq.Validate();
        Route(SpeakerPath.Combined).Validate();
        if (Dry==0 || Device.Rate!=48000 || Device.Inputs!=18 || Device.Outputs!=18 ||
            string.IsNullOrWhiteSpace(Device.Uid) || Peak is not (-54 or -48 or -42 or -36 or -30) ||
            !(Crossover>=40 && Crossover<=300) || MainEq.Path!=SpeakerPath.MainLR || SubEq.Path!=SpeakerPath.SubBus1)
            throw new ArgumentException("Kiểm tra USB 48 kHz, ba ngõ ra riêng, mục tiêu và phân tần (40–300 Hz).");
    }
}

public record Profile(Guid Id,string Name,DateTimeOffset Created,Mixer Desk,Setup Setup,EqState[] Original)
{
    public int Revision {get;set;}
    public List<AlignmentCapture> Before {get;init;}=[];
    public List<AlignmentCapture> After {get;init;}=[];
    public List<EqState> Applied {get;init;}=[];
    public Proposal[] Proposals {get;set;}=[];
    public AlignmentReport? BaselineAlignment {get;set;}
    public AlignmentReport? FinalAlignment {get;set;}
    public string Note {get;set;}="";
    public bool Complete {get;set;}
    public string Stage => Complete?"Saved":Before.Count<3?$"Baseline {Before.Count}/3":
        Proposals.Length==0?"Analyze":Applied.Count<2?$"EQ {Applied.Count}/2":
        After.Count<3?$"Verify {After.Count}/3":"Compare";
    public EqState Expected(int index)=>Applied.Count>index?Applied[index]:Original[index];
}

public record ProfileItem(Guid Id,string Name,string Stage,DateTimeOffset Created)
{
    public override string ToString()=>$"{Name} • {Stage.ViStage()} • {Created.LocalDateTime:g}";
}

public record Verification(double Before,double After,int Cells,int Available)
{
    public static Verification Compare(Profile session,int path)
    {
        var settings=path==0?session.Setup.MainEq:session.Setup.SubEq;
        var fit=session.Proposals[path];
        var a=session.Before[path].Trace.Bins;
        var b=session.After[path].Trace.Bins;
        if (a.Length!=b.Length || a.Where((bin,i)=>bin.Hz!=b[i].Hz).Any())
            throw new InvalidDataException("Lưới tần số không khớp.");
        int Cell(double f)=>(int)Math.Floor(24*Math.Log2(f/settings.LowHz));
        var targets=fit.Points.Where(x=>!x.Protected).ToDictionary(p=>Cell(p.Hz));
        var pairs=a.Zip(b).Where(x=>x.First.Valid && x.Second.Valid && double.IsFinite(x.First.Db) &&
            double.IsFinite(x.Second.Db) && x.First.Hz>=settings.LowHz && x.First.Hz<=settings.HighHz)
            .GroupBy(x=>Cell(x.First.Hz)).Where(g=>targets.ContainsKey(g.Key)).ToArray();
        if (pairs.Length<6 || pairs.Length<.7*targets.Count)
            throw new InvalidDataException("Không đủ vùng đo chung tin cậy. Đo kiểm lại.");
        static double PowerMean(IEnumerable<double> values)=>10*Math.Log10(values.Average(db=>Math.Pow(10,db/10)));
        double Score(bool after)=>Math.Sqrt(pairs.Average(g=>Math.Pow(
            PowerMean(g.Select(x=>after?x.Second.Db:x.First.Db))-targets[g.Key].Target,2)));
        return new(Score(false),Score(true),pairs.Length,targets.Count);
    }
}
