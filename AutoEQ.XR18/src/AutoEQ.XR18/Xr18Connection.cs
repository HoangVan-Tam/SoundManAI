using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using AutoEQ.Application;
using AutoEQ.Domain;

namespace AutoEQ.XR18;

public sealed class Xr18Connection(int port = 10024,bool monitorFaders=false) : IMixerConnection
{
    public static string? WriteBlock(Mixer device)=>SessionSafety.Status(device);
    public static void StopWrites(Mixer device)=>SessionSafety.Stop(device,"Người dùng đã dừng ghi.");
    static readonly string[] monitored=SyncParameter.All.Where(p=>p.Path.EndsWith("/mix/fader") ||
        p.Path.EndsWith("/mix/on")).OrderBy(p=>p.Integer).Select(p=>p.Path).ToArray();
    private static readonly byte[] Info = new Osc("/xinfo").Encode();
    private static readonly byte[] Remote = new Osc("/xremote").Encode();

    public bool Supports(Capability feature) =>
        feature is Capability.Identify or Capability.ObserveChanges;

    public async IAsyncEnumerable<ConnectionEvent> WatchAsync(IPAddress address,
        [EnumeratorCancellation] CancellationToken token)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork ||
            address.GetAddressBytes()[0] is 0 or >= 224)
            throw new ArgumentException("Dùng địa chỉ IPv4 của một thiết bị cụ thể.");

        while (true)
        {
            token.ThrowIfCancellationRequested();
            yield return new("Đang kết nối");
            string reason;
            await using (var session = Session(new(address, port), token).GetAsyncEnumerator())
            {
                while (true)
                {
                    try
                    {
                        if (!await session.MoveNextAsync()) yield break;
                    }
                    catch (SocketException e) { reason = e.SocketErrorCode.ToString(); break; }
                    catch (TimeoutException) { reason = "Không nhận được phản hồi XR18 hợp lệ"; break; }
                    yield return session.Current;
                }
            }
            yield return new($"{reason} · thử lại sau 2 giây");
            await Task.Delay(2000, token);
        }
    }

    private async IAsyncEnumerable<ConnectionEvent> Session(IPEndPoint peer,
        [EnumeratorCancellation] CancellationToken token)
    {
        using var socket = new UdpClient(AddressFamily.InterNetwork);
        socket.Connect(peer);
        using var safety=new SessionSafety(peer.Port,token);
        Mixer? device = null;
        int nextChannel=0;
        while (true)
        {
            await socket.SendAsync(Info, token);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(2000);
            bool verified = false;
            while (!deadline.IsCancellationRequested)
            {
                UdpReceiveResult packet;
                try { packet = await socket.ReceiveAsync(deadline.Token); }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { break; }
                Osc message;
                try { message = Osc.Decode(packet.Buffer); }
                catch (FormatException) { continue; }

                if (message.Path == "/xinfo")
                {
                    if (verified || message.Values is not [string ip, string name, string model, string version, ..])
                        continue;
                    static string Field(string value) => value[(value.IndexOf('=') + 1)..];
                    var identity = new Mixer(Field(ip), Field(name), Field(model), Field(version));
                    if (!IPAddress.TryParse(identity.Address, out var reported) ||
                        !peer.Address.Equals(reported) || string.IsNullOrWhiteSpace(identity.Firmware))
                        continue;
                    if (!identity.Model.Equals("XR18", StringComparison.OrdinalIgnoreCase))
                    {
                        safety.Dispose();
                        yield return new($"Thiết bị không được hỗ trợ · {identity.Model}");
                        yield break;
                    }
                    verified = true;
                    if(device!=null && device!=identity)
                    {
                        safety.Dispose();
                        yield return new("Nhận dạng XR18 thay đổi. Đã khóa ghi, hãy kết nối lại.");
                        yield break;
                    }
                    bool initial=device==null;
                    device??=identity;
                    safety.Heartbeat(device);
                    await socket.SendAsync(Remote, token);
                    deadline.CancelAfter(5000);
                    yield return new("Đã kết nối", device);
                    // Refresh a rotating subset to recover lost UDP changes.
                    if(monitorFaders)
                    {
                        for(int i=0;i<(initial?monitored.Length:12);i++)
                        {
                            await socket.SendAsync(new Osc(monitored[nextChannel]).Encode(),token);
                            nextChannel=(nextChannel+1)%monitored.Length;
                            await Task.Delay(5,token);
                        }
                    }
                }
                else if (device != null)
                {
                    safety.Observe(message);
                    yield return new("Đã kết nối", device, message.Path, message.Values);
                }
            }
            token.ThrowIfCancellationRequested();
            if (!verified) throw new TimeoutException();
        }
    }
}
