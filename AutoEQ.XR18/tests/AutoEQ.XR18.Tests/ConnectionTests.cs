using System.Net;
using System.Net.Sockets;
using AutoEQ.Domain;
using Xunit;

namespace AutoEQ.XR18.Tests;

public class ConnectionTests
{
    [Fact]
    public void WireFormat()
    {
        Assert.Equal("/xinfo\0\0,\0\0\0"u8.ToArray(), new Osc("/xinfo").Encode());
        Assert.Equal("/xremote\0\0\0\0,\0\0\0"u8.ToArray(), new Osc("/xremote").Encode());
        var packet = new Osc("/test", 1, 0.5f, "abc", new byte[] { 4 }).Encode();
        Assert.Equal("2F746573740000002C69667362000000000000013F000000616263000000000104000000",
            Convert.ToHexString(packet));
        var decoded = Osc.Decode(packet);
        Assert.Equal(1, decoded.Values[0]);
        Assert.Equal(.5f, decoded.Values[1]);
        Assert.Equal("abc", decoded.Values[2]);
        Assert.Equal(new byte[] { 4 }, (byte[])decoded.Values[3]);
        for (int i = 0; i < packet.Length; i++)
            Assert.Throws<FormatException>(() => Osc.Decode(packet[..i]));
    }

    [Theory]
    [InlineData("2F7800012C000000")]
    [InlineData("2F7800002C620000FFFFFFFF")]
    [InlineData("2F7800002C7A0000")]
    public void RejectInvalid(string hex) =>
        Assert.Throws<FormatException>(() => Osc.Decode(Convert.FromHexString(hex)));

    [Fact]
    public void ReadOnly() => Assert.Equal(new[] { Capability.Identify, Capability.ObserveChanges },
        Enum.GetValues<Capability>().Where(new Xr18Connection().Supports));

    [Theory]
    [InlineData("XR18")]
    [InlineData("XR16")]
    public async Task Session(string model)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var token = timeout.Token;
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var client = new Xr18Connection(((IPEndPoint)server.Client.LocalEndPoint!).Port);
        await using var events = client.WatchAsync(IPAddress.Loopback, token).GetAsyncEnumerator();
        Assert.True(await events.MoveNextAsync());
        var next = events.MoveNextAsync().AsTask();
        var query = await server.ReceiveAsync(token);
        Assert.Equal("/xinfo", Osc.Decode(query.Buffer).Path);
        var peer = query.RemoteEndPoint;
        await server.SendAsync(new byte[3], peer, token);
        var reply = new Osc("/xinfo", "127.0.0.1", "Desk", model, "1.20").Encode();
        await server.SendAsync(reply, peer, token);
        Assert.True(await next);
        if (model != "XR18")
        {
            Assert.StartsWith("Thiết bị không được hỗ trợ", events.Current.Status);
            Assert.False(await events.MoveNextAsync());
            Assert.Equal(0, server.Available);
            return;
        }
        Assert.Equal("Desk", events.Current.Device?.Name);
        Assert.Equal("/xremote", Osc.Decode((await server.ReceiveAsync(token)).Buffer).Path);
        await server.SendAsync(new Osc("/test", 1).Encode(), peer, token);
        Assert.True(await events.MoveNextAsync());
        Assert.Equal("/test", events.Current.Path);
        next = events.MoveNextAsync().AsTask();
        var heartbeat = await server.ReceiveAsync(token);
        Assert.Equal(peer, heartbeat.RemoteEndPoint);
        await server.SendAsync(reply, peer, token);
        Assert.True(await next);
        Assert.Equal("/xremote", Osc.Decode((await server.ReceiveAsync(token)).Buffer).Path);
        timeout.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => events.MoveNextAsync().AsTask());
    }

    [Fact]
    public async Task SilenceForcesNewHandshake()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
        var token = timeout.Token;
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var client = new Xr18Connection(((IPEndPoint)server.Client.LocalEndPoint!).Port);
        await using var events = client.WatchAsync(IPAddress.Loopback, token).GetAsyncEnumerator();
        Assert.True(await events.MoveNextAsync());
        Assert.True(await events.MoveNextAsync());
        Assert.Contains("thử lại", events.Current.Status);
        await server.ReceiveAsync(token);
        Assert.True(await events.MoveNextAsync());
        var next = events.MoveNextAsync().AsTask();
        var query = await server.ReceiveAsync(token);
        await server.SendAsync(new Osc("/xinfo", "127.0.0.1", "Desk", "device_model=XR18",
            "device_version=1.20").Encode(), query.RemoteEndPoint, token);
        Assert.True(await next);
        Assert.Equal("Đã kết nối", events.Current.Status);
    }
}
