using AutoEQ.Domain;
using System.Net;
using System.Net.Sockets;

namespace AutoEQ.XR18;

public sealed record ConsoleReading(string Model,string Name,float[] Faders,bool[] On)
{
    public static async Task<ConsoleReading> Scan(string ip,CancellationToken token,int port=10023,bool air=false)
    {
        if(!IPAddress.TryParse(ip,out var address)||address.AddressFamily!=AddressFamily.InterNetwork||
           address.GetAddressBytes()[0] is 0 or >=224)throw new IOException("Nhập IPv4 của X32 hoặc M32.");
        using var socket=new UdpClient(AddressFamily.InterNetwork);
        socket.Connect(address,port);
        async Task<Osc> Ask(string path)
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(1200);
            await socket.SendAsync(new Osc(path).Encode(),timeout.Token);
            while(true)
            {
                var response=Osc.Decode((await socket.ReceiveAsync(timeout.Token)).Buffer);
                if(response.Path==path)return response;
            }
        }
        var info=await Ask("/xinfo");
        if(info.Values is not [string host,string name,string model,string firmware,..] ||
            !(air ? model.ToUpperInvariant() is "XR18" or "X18" or "MR18" or "XR16" or "XR12" or "MR12":
                model.StartsWith("X32",StringComparison.OrdinalIgnoreCase)||model.StartsWith("M32",StringComparison.OrdinalIgnoreCase)) ||
            !IPAddress.TryParse(host,out var reported)||!reported.Equals(address))throw new IOException("Không nhận dạng được đúng dòng mixer hoặc địa chỉ.");
        int count=!air?32:model.EndsWith("12")?12:16;
        var levels=new float[count];var on=new bool[count];
        for(int i=0;i<count;i++)
        {
            string path=$"/ch/{i+1:00}/mix/";
            if((await Ask(path+"fader")).Values is not [float f] || f is not (>=0 and <=1) ||
                (await Ask(path+"on")).Values is not [int state] || state is not (0 or 1))
                throw new IOException($"Không đọc được CH {i+1}.");
            levels[i]=f;on[i]=state==1;
        }
        return new(model,name,levels,on);
    }
}

public sealed class StageBus
{
    readonly float[] initial=new float[16],current=new float[16];
    readonly Mixer device;
    readonly string folder;
    readonly int bus;
    readonly int port;
    long last;
    string PathFor(int channel)=>$"/ch/{channel:00}/mix/{bus:00}/level";
    StageBus(Mixer mixer,string root,int bus,int port)=>(device,folder,this.bus,this.port)=(mixer,root,bus,port);
    async Task Check(EqWire wire,CancellationToken token)
    {
        await wire.Identify(token);
        int first=(bus-1)/2*2+1;
        if((await wire.Query($"/config/buslink/{first}-{first+1}",token)).Values is not [0])
            throw new IOException("Chỉ hỗ trợ Monitor mono chưa ghép cặp.");
    }
    public static async Task<StageBus> Open(Mixer device,string folder,int bus,CancellationToken token,int port=10024)
    {
        if(bus is <1 or >6)throw new ArgumentOutOfRangeException(nameof(bus));
        var result=new StageBus(device,folder,bus,port);
        var wire=new EqWire(device,new EqProtocol(SpeakerPath.MainLR),port);
        await result.Check(wire,token);
        for(int i=0;i<16;i++)
        {
            string path=result.PathFor(i+1);
            result.initial[i]=result.current[i]=SyncParameter.Find(path)!.Decode((await wire.Query(path,token)).Values);
        }
        return result;
    }
    public float Level(int index)=>current[index];
    public static float Limit(float initial,float current,float request)
    {
        if(initial is not (>0 and <=1) || current is not (>0 and <=1) || request is not (>=0 and <=.75f))
            throw new InvalidOperationException("Không mở đường đang tắt.");
        double start=BandLevels.Db(initial),now=BandLevels.Db(current);
        double max=Math.Max(start,Math.Min(-12,start+3));
        return BandLevels.Raw(Math.Clamp(BandLevels.Db(request),Math.Max(start-12,now-1),Math.Min(max,now+1)));
    }
    public async Task Adjust(int channel,float requested,CancellationToken token)
    {
        if(channel is <1 or >16 || Environment.TickCount64-last<350)throw new IOException("Chờ đọc lại Monitor.");
        int i=channel-1;
        float target=Limit(initial[i],current[i],requested);
        var wire=new EqWire(device,new EqProtocol(SpeakerPath.MainLR),port);
        await Check(wire,token);
        using var sync=new MixerSync(device,folder,port);
        if(sync.Pending!=null)throw new IOException("Còn bản lưu cần xử lý trong Cài đặt.");
        sync.Select(SyncParameter.Find(PathFor(channel))!);
        await sync.Refresh();
        if(sync.Value!=current[i])throw new IOException("Send đã đổi từ ngoài. Mở lại phiên Monitor.");
        token.ThrowIfCancellationRequested();
        if(Math.Abs(target-current[i])<.0011)return;
        await sync.SendMonitor(target,token);
        await sync.Keep(true);
        current[i]=sync.Value!.Value;
        last=Environment.TickCount64;
    }
}
