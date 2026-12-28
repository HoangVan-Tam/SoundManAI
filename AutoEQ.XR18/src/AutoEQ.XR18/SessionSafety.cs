using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using AutoEQ.Domain;

namespace AutoEQ.XR18;

// A mixer record can have the same values after reconnect. Only the original
// reference belongs to this heartbeat stream, never a copy from disk.
internal sealed class SessionSafety(int port,CancellationToken connection,Func<long>? clock=null):IDisposable
{
    static readonly ConditionalWeakTable<Mixer,SessionSafety> sessions=new();
    readonly int remotePort=port;
    readonly object gate=new();
    readonly Dictionary<string,float> previous=[];
    readonly Dictionary<string,(float Value,long Until)> expected=[];
    long deadline;
    Mixer? owner;
    string? fault;
    long Now=>clock?.Invoke()??Environment.TickCount64;

    internal void Heartbeat(Mixer device)
    {
        lock(gate)
        {
            if(owner==null)
            {
                owner=device;
                sessions.Add(device,this);
            }
            else if(!ReferenceEquals(owner,device))fault="Nhận dạng XR18 thay đổi.";
            else CheckExpiry();
            deadline=Now+7000;
        }
    }
    void CheckExpiry()
    {
        if(connection.IsCancellationRequested || Now>=deadline)
            fault??="Mất kết nối hoặc quá hạn phản hồi XR18.";
    }
    internal string? Fault
    {
        get{lock(gate){CheckExpiry();return fault;}}
    }
    internal static string? Status(Mixer device)=>sessions.TryGetValue(device,out var s)?
        s.Fault:"Không có phiên XR18 đang theo dõi.";
    internal static void Stop(Mixer device,string reason)
    {
        if(sessions.TryGetValue(device,out var s))
            lock(s.gate)s.fault??=reason;
    }
    // A readback can arrive before /xremote, or be the only echo on a lossy network.
    internal static void Readback(Mixer device,Osc msg)
    {
        if(!Tracked(msg.Path) || !sessions.TryGetValue(device,out var s))return;
        lock(s.gate)
        {
            if(s.expected.ContainsKey(msg.Path) || !s.previous.ContainsKey(msg.Path))s.Observe(msg);
        }
    }
    static bool Tracked(string path)=>SyncParameter.Find(path)!=null &&
        (path.EndsWith("/fader") || path.EndsWith("/level") || path.EndsWith("/mix/on"));

    internal void Observe(Osc message)
    {
        string path=message.Path;
        if(!Tracked(path))return;
        lock(gate)
        {
            if(fault!=null)return;
            float value;
            try{value=SyncParameter.Find(path)!.Decode(message.Values);}
            catch(InvalidDataException){fault=$"Giá trị OSC bất thường tại {path}.";return;}
            bool known=previous.TryGetValue(path,out float old);
            previous[path]=value;
            if(expected.TryGetValue(path,out var echo))
            {
                if(Now<=echo.Until && Math.Abs(value-echo.Value)<=.0011f)
                {
                    expected.Remove(path);
                    return;
                }
                if(Now>echo.Until)expected.Remove(path);
            }
            if(!known || value<=old)return;
            if(path.EndsWith("/mix/on"))fault=$"Bật tiếng ngoài dự kiến tại {path}.";
            else if(BandLevels.Db(value)-BandLevels.Db(old)>=6-1e-5)
                fault=$"Mức tăng ngoài dự kiến từ {BandLevels.Label(old)} lên {BandLevels.Label(value)} dB tại {path}.";
        }
    }
    internal static ValueTask<int> Send(Mixer device,UdpClient socket,byte[] packet,CancellationToken token)
    {
        if(!sessions.TryGetValue(device,out var s))throw new IOException("Đã khóa ghi. Kết nối lại XR18.");
        lock(s.gate)
        {
            s.CheckExpiry();
            if(s.fault!=null)throw new IOException("Đã khóa ghi. "+s.fault);
            if(socket.Client.RemoteEndPoint is not IPEndPoint peer || peer.Port!=s.remotePort ||
                !peer.Address.Equals(IPAddress.Parse(device.Address)))throw new IOException("Sai đích OSC.");
            token.ThrowIfCancellationRequested();
            var msg=Osc.Decode(packet);
            if(Tracked(msg.Path))
                s.expected[msg.Path]=(SyncParameter.Find(msg.Path)!.Decode(msg.Values),s.Now+1500);
            return socket.SendAsync(packet,token);
        }
    }
    public void Dispose()
    {
        lock(gate)
        {
            fault??="Phiên XR18 đã kết thúc.";
            if(owner!=null)sessions.Remove(owner);
        }
    }
}
