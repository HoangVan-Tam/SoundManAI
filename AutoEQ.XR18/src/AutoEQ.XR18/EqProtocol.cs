using System.Net;
using System.Net.Sockets;
using AutoEQ.Domain;

namespace AutoEQ.XR18;

public sealed record EqState(Dictionary<string,float> Values)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public int Bands=>Values.ContainsKey("5/type")?6:4;
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Linked=>Values.Any(k=>EqProtocol.IsLink(k.Key) && k.Value!=0);
    public EqState Copy() => new(new Dictionary<string,float>(Values));
    public bool Same(EqState other) => Values.Count == other.Values.Count &&
        Values.All(k => other.Values.TryGetValue(k.Key,out var v) && v == k.Value);
    public Peq Band(int i) => new(20*Math.Pow(1000,Values[$"{i}/f"]),
        30.0*Values[$"{i}/g"]-15,10*Math.Pow(.03,Values[$"{i}/q"]));
    public int Type(int i) => (int)Values[$"{i}/type"];
    public bool Flat(int i) => Type(i) is >=1 and <=4 && Values[$"{i}/g"] == .5f;
}

public sealed class EqProtocol
{
    public SpeakerPath Output { get; }
    public string Root { get; }
    public const string Link = "/config/buslink/1-2";
    public IReadOnlyList<string> Keys { get; }
    internal static bool IsLink(string key)=>key.StartsWith("/config/",StringComparison.Ordinal);
    public EqProtocol(SpeakerPath path)
    {
        Output = path;
        Root = path switch
        {
            SpeakerPath.MainLR => "/lr/eq/",
            SpeakerPath.AuxStereo => "/rtn/aux/eq/",
            _ when path.Bus()>0 => $"/bus/{path.Bus()}/eq/",
            _ when path.Channel()>0 => $"/ch/{path.Channel():00}/eq/",
            _ => throw new ArgumentOutOfRangeException(nameof(path))
        };
        var keys = new List<string> { "mode","on" };
        bool channel=path.Channel()>0;
        if(channel || path==SpeakerPath.AuxStereo) keys.Remove("mode");
        if(path!=SpeakerPath.MainLR && path!=SpeakerPath.AuxStereo)
        {
            int n=channel?path.Channel():path.Bus();
            int odd=n-(n-1)%2;
            keys.Add($"/config/{(channel?"ch":"bus")}link/{odd}-{odd+1}");
        }
        for (int i=1;i<=(channel || path==SpeakerPath.AuxStereo?4:6);i++)
            foreach (var field in new[]{"type","f","q","g"}) keys.Add($"{i}/{field}");
        Keys = keys.AsReadOnly();
    }

    public string Address(string key) => !Keys.Contains(key) ? throw new ArgumentException("Trường EQ không xác định") :
        IsLink(key) ? key : Root+key;
    internal static bool Integer(string key) => IsLink(key) || key is "mode" or "on" || key.EndsWith("/type",StringComparison.Ordinal);
    public static float Encode(double value,string field) => field switch
    {
        "f" when value is >=20 and <=20000 => (float)(Math.Log(value/20)/Math.Log(1000)),
        "g" when value is >=-15 and <=15 => (float)((value+15)/30),
        "q" when value is >=.3 and <=10 => (float)(Math.Log(value/10)/Math.Log(.03)),
        _ => throw new ArgumentOutOfRangeException(nameof(value))
    };

    public void Check(string key,float value)
    {
        _ = Address(key);
        int max = key == "mode" ? 2 : key.EndsWith("/type",StringComparison.Ordinal) ? 5 : 1;
        if (!float.IsFinite(value) || value<0 || value>max || Integer(key) && value!=MathF.Truncate(value))
            throw new InvalidDataException($"Giá trị XR18 không hợp lệ tại {key}");
    }

    internal static bool Matches(string key,float wanted,float actual)
    {
        // Acceptance bounds, not assumed firmware step sizes. Never treat unchanged output as a successful write.
        double tolerance = key[^1] switch { 'f'=>.0026, 'q'=>.0101, 'g'=>.0017, _=>0 };
        return Math.Abs(wanted-actual)<=tolerance;
    }

    internal Osc Set(string key,float value)
    {
        Check(key,value);
        if (IsLink(key) || key=="mode") throw new InvalidOperationException("Trường chỉ đọc");
        object arg = Integer(key) ? (object)(int)value : value;
        return new Osc(Address(key),arg);
    }
}

internal interface IEqWire
{
    Task Identify(CancellationToken token);
    Task<float> Read(string key,CancellationToken token);
    Task Write(string key,float value,CancellationToken token);
}

internal sealed class EqWire(Mixer mixer, EqProtocol protocol, int port=10024) : IEqWire
{
    private readonly IPEndPoint peer = new(IPAddress.Parse(mixer.Address),port);

    // Isolate each query from subscription traffic and unsolicited echoes of writes.
    internal async Task<Osc> Query(string path,CancellationToken token)
    {
        for (int attempt=0;attempt<2;attempt++)
        {
            using var socket = new UdpClient(AddressFamily.InterNetwork);
            socket.Connect(peer);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(750);
            try
            {
                await socket.SendAsync(new Osc(path).Encode(),deadline.Token);
                while (true)
                {
                    var packet = await socket.ReceiveAsync(deadline.Token);
                    var reply = Osc.Decode(packet.Buffer);
                    if(reply.Path==path)
                    {
                        SessionSafety.Readback(mixer,reply);
                        return reply;
                    }
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        }
        SessionSafety.Stop(mixer,$"XR18 không phản hồi tại {path}.");
        throw new TimeoutException($"XR18 không phản hồi tại {path}.");
    }

    public async Task Identify(CancellationToken token)
    {
        var msg = await Query("/xinfo",token);
        static string Field(string s) => s[(s.IndexOf('=')+1)..];
        if (msg.Values is not [string ip,string name,string model,string version,..] ||
            new Mixer(Field(ip),Field(name),Field(model),Field(version))!=mixer ||
            !mixer.Model.Equals("XR18",StringComparison.OrdinalIgnoreCase))
        {
            SessionSafety.Stop(mixer,"Nhận dạng bàn trộn đã thay đổi.");
            throw new IOException("Nhận dạng bàn trộn đã thay đổi.");
        }
    }

    public async Task<float> Read(string key,CancellationToken token)
    {
        var msg = await Query(protocol.Address(key),token);
        float value = msg.Values switch
        {
            [int i] when EqProtocol.Integer(key) => i,
            [float f] when !EqProtocol.Integer(key) => f,
            _ => throw new IOException($"Đối số OSC không đúng tại {msg.Path}")
        };
        protocol.Check(key,value);
        return value;
    }

    public async Task Write(string key,float value,CancellationToken token)
    {
        using var socket = new UdpClient(AddressFamily.InterNetwork);
        socket.Connect(peer);
        await SessionSafety.Send(mixer,socket,protocol.Set(key,value).Encode(),token);
        await Task.Delay(35,token);
    }
}
