using System.Globalization;
using System.Net;
using System.Net.Sockets;
namespace AutoEQ.XR18;

internal readonly record struct FxNumber(float Value,bool Integer=false)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public object Argument=>Integer?(object)checked((int)Value):Value;
}
internal interface IFxSetupWire
{
    Task<FxNumber> Get(string key,CancellationToken ct);
    Task Put(string key,FxNumber value,CancellationToken ct);
    Task<string[]> Node(string key,CancellationToken ct);
}

internal sealed partial class StripWire:IFxSetupWire
{
    public async Task<FxNumber> Get(string key,CancellationToken ct)
    {
        var msg=await wire.Query(key,ct);
        return msg.Values switch
        {
            [int i] when i is >=0 and <=255=>new(i,true),
            [float f] when f is >=0 and <=1=>new(f),
            _=>throw new IOException($"Sai kiểu dữ liệu FX tại {key}.")
        };
    }
    public async Task Put(string key,FxNumber value,CancellationToken ct)
    {
        using var socket=new UdpClient(AddressFamily.InterNetwork);
        socket.Connect(IPAddress.Parse(mixer.Address),10024);
        await SessionSafety.Send(mixer,socket,new Osc(key,value.Argument).Encode(),ct);
        await Task.Delay(key.EndsWith("/type")?250:45,ct);
    }
    internal static string[] DecodeNode(byte[] bytes,string key)
    {
        // X AIR replies may use the literal OSC address "node" without a leading slash.
        if(bytes.AsSpan().StartsWith("node\0\0\0\0"u8))"/node"u8.CopyTo(bytes);
        var reply=Osc.Decode(bytes);
        if(reply.Path is not ("/node" or "/") || reply.Values is not [string line])
            throw new IOException("Phản hồi /node không hợp lệ.");
        var fields=line.TrimEnd('\a','\n','\r',' ').Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        if(fields.Length<2 || fields[0]!=key)throw new IOException($"Sai đường đọc {key}.");
        return fields[1..];
    }
    public async Task<string[]> Node(string key,CancellationToken ct)
    {
        for(int i=0;i<3;i++)
        {
            using var socket=new UdpClient(AddressFamily.InterNetwork);
            socket.Connect(IPAddress.Parse(mixer.Address),10024);
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(900);
            try
            {
                await socket.SendAsync(new Osc("/node",key.TrimStart('/')).Encode(),timeout.Token);
                return DecodeNode((await socket.ReceiveAsync(timeout.Token)).Buffer,key);
            }
            catch(OperationCanceledException) when(!ct.IsCancellationRequested){}
        }
        throw new IOException($"Không đọc được đơn vị thực tại {key}.");
    }
}

internal sealed partial class MockStrip:IFxSetupWire
{
    readonly Dictionary<string,bool> formats=[];
    internal Func<string,string[],string[]>? NodeOverride {get;set;}
    public async Task<FxNumber> Get(string key,CancellationToken ct)
    {
        bool integer=formats.GetValueOrDefault(key,key.EndsWith("/type") || key.EndsWith("/on") ||
            key.EndsWith("/lr") || key.EndsWith("/tap") || key.EndsWith("/insert"));
        return new(await Read(key,integer,ct),integer);
    }
    public Task Put(string key,FxNumber value,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        formats[key]=value.Integer;
        return Write(key,value.Value,ct);
    }
    public async Task<string[]> Node(string key,CancellationToken ct)
    {
        string root=key[..5];
        int type=(int)await Read(root+"/type",true,ct);
        float P(int n)=>Values.GetValueOrDefault($"{root}/par/{n:00}");
        string[] fields=[AutoFxMap.Names[type],"OFF"];
        if(key.EndsWith("/par"))
        {
            fields=Enumerable.Repeat("0",64).ToArray();
            string Show(double x)=>x.ToString("0.##",CultureInfo.InvariantCulture);
            if(type==0)fields[1]=Show(.2*Math.Pow(25,P(2)));
            if(type==3)fields[1]=Show(.3*Math.Pow(29/.3,P(2)));
            if(type==10)
            {
                fields[1]=Show(Math.Round(1+2999*P(2)));
                fields[9]=Show(P(10)*100);fields[10]=Show(P(11)*100);
            }
            if(type==11){fields[0]=Show(Math.Round(1+2999*P(1)));fields[3]=Show(P(4)*100);}
        }
        return NodeOverride?.Invoke(key,fields)??fields;
    }
}
