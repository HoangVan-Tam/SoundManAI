using System.Net;
using System.Net.Sockets;
using AutoEQ.Domain;

namespace AutoEQ.XR18;

public static class AutoDiscovery
{
    public static Mixer? Identify(byte[] data,IPEndPoint peer)
    {
        if(peer.Port!=10024)return null;
        try
        {
            var msg=Osc.Decode(data);
            if(msg.Path!="/xinfo" || msg.Values is not [string addr,string name,string model,string fw,..])return null;
            static string Field(string s)=>s[(s.IndexOf('=')+1)..];
            if(Field(addr)!=peer.Address.ToString() || !Field(model).Equals("XR18",StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrWhiteSpace(Field(fw)))return null;
            return new(Field(addr),Field(name),Field(model),Field(fw));
        }
        catch(FormatException){return null;}
    }

    public static async Task<Mixer[]> Find(CancellationToken token,string? previous=null)
    {
        using var socket=new UdpClient(AddressFamily.InterNetwork){EnableBroadcast=true};
        var destinations=new HashSet<IPAddress>{IPAddress.Broadcast};
        if(IPAddress.TryParse(previous,out var known) && known.AddressFamily==AddressFamily.InterNetwork &&
            known.GetAddressBytes()[0] is >0 and <224)destinations.Add(known);
        foreach(var nic in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
        {
            if(nic.OperationalStatus!=System.Net.NetworkInformation.OperationalStatus.Up ||
               nic.NetworkInterfaceType is not (System.Net.NetworkInformation.NetworkInterfaceType.Ethernet or System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211))continue;
            foreach(var a in nic.GetIPProperties().UnicastAddresses)
            {
                if(a.Address.AddressFamily!=AddressFamily.InterNetwork || a.PrefixLength is <8 or >30)continue;
                var address=a.Address.GetAddressBytes();
                var mask=a.IPv4Mask.GetAddressBytes();
                for(int i=0;i<4;i++)address[i]|=(byte)~mask[i];
                destinations.Add(new IPAddress(address));
            }
        }
        var query=new Osc("/xinfo").Encode();
        bool sent=false;
        foreach(var destination in destinations)
        {
            try{await socket.SendAsync(query,new IPEndPoint(destination,10024),token);sent=true;}
            catch(SocketException){ }
        }
        if(!sent)return [];
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(1100);
        var found=new HashSet<Mixer>();
        try
        {
            while(true)
            {
                deadline.Token.ThrowIfCancellationRequested();
                var packet=await socket.ReceiveAsync(deadline.Token);
                if(Identify(packet.Buffer,packet.RemoteEndPoint) is {} device)found.Add(device);
            }
        }
        catch(OperationCanceledException) when(!token.IsCancellationRequested){return found.ToArray();}
    }
}
