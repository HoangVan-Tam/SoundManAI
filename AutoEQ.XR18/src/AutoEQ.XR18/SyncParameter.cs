namespace AutoEQ.XR18;

public sealed class SyncParameter
{
    public string Path {get;}
    public string Group {get;}
    public string Name {get;}
    public int Maximum=>Path.EndsWith("/dyn/ratio")?11:1;
    public bool Integer=>Maximum==11 || Path.EndsWith("/on");
    public static IReadOnlyList<SyncParameter> All {get;}=Build().ToList().AsReadOnly();
    static readonly Dictionary<string,SyncParameter> byPath=All.ToDictionary(p=>p.Path);

    SyncParameter(string group,string name,string path)=>(Group,Name,Path)=(group,name,path);
    public static SyncParameter? Find(string path)=>byPath.GetValueOrDefault(path);
    static IEnumerable<SyncParameter> Build()
    {
        for(int n=1;n<=27;n++)
        {
            string group=n<=16?$"CH {n:00}":n==17?"Main LR":n<=23?$"Bus {n-17}":$"FX Return {n-23}";
            string root=n<=16?$"/ch/{n:00}":n==17?"/lr":n<=23?$"/bus/{n-17}":$"/rtn/{n-23}";
            yield return new(group,"Fader",root+"/mix/fader");
            yield return new(group,"Bật / Mute",root+"/mix/on");
            if(n>16)continue;
            yield return new(group,"Pan",root+"/mix/pan");
            for(int i=1;i<=10;i++)
                yield return new(group,i<=6?$"Monitor {i}":$"FX Send {i-6}",$"{root}/mix/{i:00}/level");
            for(int i=1;i<=4;i++)
            {
                yield return new(group,$"EQ {i} • Tần số",$"{root}/eq/{i}/f");
                yield return new(group,$"EQ {i} • Gain",$"{root}/eq/{i}/g");
                yield return new(group,$"EQ {i} • Q",$"{root}/eq/{i}/q");
            }
            yield return new(group,"Compressor • Ngưỡng",root+"/dyn/thr");
            yield return new(group,"Compressor • Tỉ lệ",root+"/dyn/ratio");
            yield return new(group,"Compressor • Bù mức",root+"/dyn/mgain");
            yield return new(group,"Gate • Ngưỡng",root+"/gate/thr");
            yield return new(group,"Gate • Mức giảm",root+"/gate/range");
        }
    }

    internal float Decode(IReadOnlyList<object>? values)=>values switch
    {
        [int i] when Integer && i>=0 && i<=Maximum=>i,
        [float f] when !Integer && f is >=0 and <=1=>f,
        _=>throw new InvalidDataException($"Dữ liệu OSC không hợp lệ tại {Path}.")
    };
    internal Osc Encode(float value)
    {
        object arg=Integer?(object)(int)value:value;
        if(Decode([arg])!=value)throw new InvalidDataException("Giá trị không hợp lệ.");
        return new Osc(Path,arg);
    }
    public string Display(float v)=>Path.Split('/')[^1] switch
    {
        "fader" or "level"=>v==0?"−∞ dB":$"{BandLevels.Db(v):0.0} dB",
        "on"=>v==0?"Mute":"Bật",
        "pan"=>Math.Abs(v-.5)<.001?"Giữa":$"{(v<.5?"L":"R")} {Math.Abs(200*v-100):0}",
        "f"=>$"{20*Math.Pow(1000,v):0} Hz",
        "g"=>$"{30*v-15:0.0} dB",
        "q"=>$"Q {10*Math.Pow(.03,v):0.00}",
        "ratio"=>$"{BandDesk.RatioAt(v):0.##} : 1",
        "mgain"=>$"{24*v:0.0} dB",
        "range"=>$"{3+57*v:0.0} dB",
        _=>$"{(v-1)*(Path.Contains("/gate/")?80:60):0.0} dB"
    };
}
