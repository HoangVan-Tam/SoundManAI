using AutoEQ.Domain;
using System.Net;
using System.Net.Sockets;
using Xunit;

namespace AutoEQ.XR18.Tests;

public sealed class MixerSyncTests:IAsyncLifetime
{
    readonly DirectoryInfo folder=Directory.CreateTempSubdirectory("xr-sync-");
    readonly UdpClient server=new(new IPEndPoint(IPAddress.Loopback,0));
    readonly CancellationTokenSource stop=new(TimeSpan.FromSeconds(30));
    readonly Mixer mixer=new("127.0.0.1","Bench","XR18","1.20");
    int Port=>((IPEndPoint)server.Client.LocalEndPoint!).Port;
    MixerSync Open()=>new(mixer,folder.FullName,Port);
    SessionSafety safety=null!;
    Task worker=Task.CompletedTask;
    volatile float fader=.5f;
    volatile int writes;
    volatile bool drop,ignoreWrite;
    volatile string name="Bench";
    const string Path="/ch/01/mix/fader";

    public Task InitializeAsync()
    {
        safety=new(Port,stop.Token);
        safety.Heartbeat(mixer);
        worker=Serve();
        return Task.CompletedTask;
    }
    async Task Serve()
    {
        while(true)
        {
            var packet=await server.ReceiveAsync(stop.Token);
            var msg=Osc.Decode(packet.Buffer);
            if(msg.Path=="/xremote" || drop)continue;
            if(msg.Values is [float v])
            {
                Assert.Equal(Path,msg.Path);
                writes++;
                if(!ignoreWrite)fader=v;
            }
            var reply=msg.Path=="/xinfo"?new Osc(msg.Path,"127.0.0.1",name,"XR18","1.20"):new Osc(msg.Path,fader);
            await server.SendAsync(reply.Encode(),packet.RemoteEndPoint,stop.Token);
        }
    }
    public async Task DisposeAsync()
    {
        safety.Dispose();
        stop.Cancel();
        try{await worker;}catch(OperationCanceledException){}
        server.Dispose();stop.Dispose();
        folder.Delete(true);
    }

    [Fact]
    public async Task ShadowReadsOnlyAndConvertsParameters()
    {
        var values=await ExpertMix.Observe(mixer,1,stop.Token,Port);
        Assert.Equal(-10,values[0]);
        Assert.Equal(-30,values[5]);
        Assert.Equal(-40,values[6]);
        Assert.Equal(0,values[1]);
        Assert.Equal(-10,values[10]);
        Assert.Equal(0,writes);
    }

    [Fact]
    public async Task ManualStopLeavesReadOnlyAccessAndBlocksNewSends()
    {
        using var sync=Open();
        await sync.Refresh();
        Xr18Connection.StopWrites(mixer);
        await sync.Refresh();
        Assert.Equal(.5f,sync.Value);
        await Assert.ThrowsAsync<IOException>(()=>sync.Apply(.4f,true));
        Assert.Equal(0,writes);
        Assert.Null(sync.Pending);
    }

    [Fact]
    public async Task TimeoutLatchesWriteBlockAfterResponsesResume()
    {
        using var sync=Open();
        await sync.Refresh();
        drop=true;
        await Assert.ThrowsAsync<TimeoutException>(()=>sync.Apply(.4f,true));
        drop=false;
        await sync.Refresh();
        await Assert.ThrowsAsync<IOException>(()=>sync.Apply(.4f,true));
        Assert.Equal(0,writes);
    }

    [Fact]
    public async Task EditedBackupCannotBeRestoredOrLoaded()
    {
        using var sync=Open();
        await sync.Refresh();
        await sync.Apply(.4f,true);
        var file=Assert.Single(folder.GetFiles("sync-*.json"));
        var json=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file.FullName))!.AsObject();
        json["Before"]=.9f;
        File.WriteAllText(file.FullName,json.ToJsonString());
        await Assert.ThrowsAsync<InvalidDataException>(()=>sync.Restore(true));
        Assert.Throws<InvalidDataException>(()=>Open());
        Assert.Equal(1,writes);
        Assert.Equal(.4f,fader);
    }

    [Fact]
    public async Task MissingBackupFieldCannotSilentlyBecomeZero()
    {
        using var sync=Open();
        await sync.Refresh();
        await sync.Apply(.4f,true);
        var file=Assert.Single(folder.GetFiles("sync-*.json"));
        var json=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file.FullName))!.AsObject();
        json.Remove("Before");
        json.Remove("Checksum");
        File.WriteAllText(file.FullName,json.ToJsonString());
        Assert.Throws<InvalidDataException>(()=>Open());
    }

    [Fact]
    public async Task SubscribedSessionSeedsAllFadersWithReadOnlyQueries()
    {
        var client=new Xr18Connection(Port,true);
        await using var watch=client.WatchAsync(IPAddress.Loopback,stop.Token).GetAsyncEnumerator();
        var found=new HashSet<string>();
        while(found.Count<16 && await watch.MoveNextAsync())
            if(watch.Current.Path is {} path)found.Add(path);
        Assert.Contains("/ch/16/mix/fader",found);
        Assert.Equal(0,writes);
    }

    [Fact]
    public async Task ExternalChangesAndRepeatedEchoesNeverTriggerWrites()
    {
        using var sync=Open();
        await sync.Refresh();
        Assert.False(sync.Observe(Path,[.5f]));
        Assert.False(sync.Observe(Path,[1]));
        Assert.False(sync.Observe(Path,[float.NaN]));
        Assert.False(sync.Observe("/ch/02/mix/fader",[.7f]));
        Assert.True(sync.Observe(Path,[.6f]));
        Assert.False(sync.Observe(Path,[.6f]));
        Assert.Equal(.6f,sync.Value);
        Assert.Equal(0,writes);
    }

    [Fact]
    public async Task OneWritePerApprovalAndRestoreAcrossRestart()
    {
        using(var first=Open())
        {
            await first.Refresh();
            await Assert.ThrowsAsync<InvalidOperationException>(()=>first.Apply(.4f,false));
            await first.Apply(.5f,true);
            Assert.Equal(0,writes);
            await first.Apply(.4f,true);
            Assert.Equal(.4f,first.Value);
            Assert.False(first.Observe(Path,[.4f]));
            await Assert.ThrowsAsync<InvalidOperationException>(()=>first.Apply(.3f,true));
            Assert.Equal(1,writes);
        }
        using var second=Open();
        Assert.NotNull(second.Pending);
        await second.Refresh();
        await second.Restore(true);
        Assert.Equal(.5f,fader);
        Assert.Equal(2,writes);
        Assert.Null(second.Pending);
    }

    [Fact]
    public async Task RefusesConflictingExternalEditBeforeWriteOrUndo()
    {
        using var sync=Open();
        await sync.Refresh();
        fader=.7f;
        await Assert.ThrowsAsync<IOException>(()=>sync.Apply(.3f,true));
        Assert.Equal(0,writes);
        await sync.Refresh();
        await sync.Apply(.3f,true);
        fader=.6f;
        await sync.Refresh();
        await Assert.ThrowsAsync<IOException>(()=>sync.Restore(true));
        Assert.Equal(.6f,fader);
        Assert.Equal(1,writes);
        Assert.NotNull(sync.Pending);
    }

    [Fact]
    public async Task KeepRechecksDeviceBeforeDiscardingBackup()
    {
        using var sync=Open();
        await sync.Refresh();
        await sync.Apply(.3f,true);
        fader=.6f;
        await Assert.ThrowsAsync<IOException>(()=>sync.Keep(true));
        Assert.NotNull(sync.Pending);
        await sync.Keep(true);
        Assert.Null(sync.Pending);
        Assert.Equal(1,writes);
    }

    [Fact]
    public async Task FailedReadbackKeepsBackupWithoutRetryingWrite()
    {
        using var sync=Open();
        await sync.Refresh();
        ignoreWrite=true;
        await Assert.ThrowsAsync<IOException>(()=>sync.Apply(.3f,true));
        Assert.NotNull(sync.Pending);
        await sync.Refresh();
        await sync.Restore(true);
        Assert.Null(sync.Pending);
        Assert.Equal(1,writes);
    }

    [Fact]
    public async Task WrongIdentityLocksWritesUntilReconnect()
    {
        var sync=Open();
        await sync.Refresh();
        name="Other";
        await Assert.ThrowsAsync<IOException>(()=>sync.Apply(.2f,true));
        name="Bench";
        await sync.Refresh();
        await Assert.ThrowsAsync<IOException>(()=>sync.Apply(.2f,true));
        Assert.NotNull(Xr18Connection.WriteBlock(mixer));
        Assert.Equal(0,writes);
        sync.Dispose();
    }

    [Fact]
    public async Task DisconnectCancelsWrite()
    {
        var sync=Open();
        await sync.Refresh();
        drop=true;
        var write=sync.Apply(.2f,true);
        sync.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>write);
        Assert.Equal(0,writes);
    }

    [Fact]
    public void OnlyKnownParametersAndMatchingOscTypesAreAccepted()
    {
        Assert.Null(SyncParameter.Find("/headamp/00/phantom"));
        foreach(var p in SyncParameter.All)
        {
            float value=p.Integer?1:.5f;
            var packet=Osc.Decode(p.Encode(value).Encode());
            Assert.Equal(value,p.Decode(packet.Values));
            Assert.Throws<InvalidDataException>(()=>p.Encode(float.NaN));
            Assert.Throws<InvalidDataException>(()=>p.Encode(p.Maximum+1));
        }
    }
}
