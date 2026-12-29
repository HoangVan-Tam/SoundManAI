using AutoEQ.Domain;
using System.Net;
using System.Net.Sockets;
using Xunit;

namespace AutoEQ.XR18.Tests;

public class ReleaseTests
{
    [Fact]
    public async Task RecorderPreservesAllChannelsAndStereoJoinsInOrder()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var capture=new ConcertAudio(folder.FullName);
            var block=new float[18*1000];
            for(int i=0;i<block.Length;i++)block[i]=(i%18+1)*.001f;
            capture.Push(block,1000);
            Array.Clear(block);
            await capture.DisposeAsync();
            Assert.Null(capture.Error);
            string[] files=Directory.GetFiles(capture.DirectoryName);
            using var wav=new SoundcheckRecording(files);
            Assert.Equal(18,wav.Channels);
            Assert.Equal(1000,wav.Frames);
            Assert.Equal(512,wav.Read(block));
            for(int i=0;i<18;i++)Assert.Equal((i+1)*.001f,block[i],5);
            var processors=Enumerable.Range(0,16).Select(_=>new ChannelProcessing()).ToArray();
            var mix=new SoundcheckMix(new ConsoleMix(),processors,_=>.5f,(_,_)=>0,1,18);
            string file=Path.Combine(folder.FullName,"mix.wav");
            Assert.Throws<OperationCanceledException>(()=>ConcertAudio.Export([files],file,mix,true,new(true)));
            Assert.False(File.Exists(file));
            ConcertAudio.Export([files,files],file,mix,true,default);
            using var stereo=new SoundcheckRecording([file]);
            Assert.Equal(2,stereo.Channels);Assert.Equal(2000,stereo.Frames);
            stereo.Read(block);
            Assert.True(block[200]>0);
        }
        finally{folder.Delete(true);}
    }

    [Theory]
    [InlineData("X32")]
    [InlineData("M32R")]
    [InlineData("MR18")]
    [InlineData("XR12")]
    public async Task ReadsConsoleWithoutWrites(string family)
    {
        using var socket=new UdpClient(new IPEndPoint(IPAddress.Loopback,0));
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        int count=family=="MR18"?16:family=="XR12"?12:32;
        var read=ConsoleReading.Scan("127.0.0.1",stop.Token,((IPEndPoint)socket.Client.LocalEndPoint!).Port,count!=32);
        for(int i=0;i<=count*2;i++)
        {
            var msg=await socket.ReceiveAsync(stop.Token);
            var osc=Osc.Decode(msg.Buffer);Assert.Empty(osc.Values);
            var reply=i==0?new Osc("/xinfo","127.0.0.1","Test",family,"4.0"):
                i%2==1?new Osc(osc.Path,.5f):new Osc(osc.Path,i==count*2?0:1);
            await socket.SendAsync(reply.Encode(),msg.RemoteEndPoint,stop.Token);
        }
        var state=await read;
        Assert.Equal(family,state.Model);Assert.Equal(.5f,state.Faders[count-1]);Assert.False(state.On[count-1]);
    }

    [Fact]
    public void MonitorNeverOpensClosedSendOrExceedsCeiling()
    {
        Assert.Throws<InvalidOperationException>(()=>StageBus.Limit(0,0,.7f));
        float value=BandLevels.Raw(-20);
        Assert.Equal(-19,BandLevels.Db(StageBus.Limit(value,value,.75f)),3);
        for(int i=0;i<20;i++)value=StageBus.Limit(BandLevels.Raw(-20),value,.75f);
        Assert.Equal(-17,BandLevels.Db(value),3);
        var hot=BandLevels.Raw(-8);
        Assert.Equal(hot,StageBus.Limit(hot,hot,.75f));
    }

    [Fact]
    public async Task MemberCanOnlyChangeOneAssignedSendWithReadback()
    {
        using var socket=new UdpClient(new IPEndPoint(IPAddress.Loopback,0));
        int port=((IPEndPoint)socket.Client.LocalEndPoint!).Port;
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var safety=new SessionSafety(port,stop.Token);
        var mixer=new Mixer("127.0.0.1","Test","XR18","1.20");
        safety.Heartbeat(mixer);
        var folder=Directory.CreateTempSubdirectory();
        int writes=0;
        async Task Serve()
        {
            float level=.5f;
            while(!stop.IsCancellationRequested)
            {
                var msg=await socket.ReceiveAsync(stop.Token);
                var osc=Osc.Decode(msg.Buffer);
                if(osc.Values is [float value])
                {
                    Assert.Equal("/ch/03/mix/02/level",osc.Path);level=value;writes++;continue;
                }
                var reply=osc.Path switch{
                    "/xinfo"=>new Osc(osc.Path,"127.0.0.1","Test","XR18","1.20"),
                    "/config/buslink/1-2"=>new Osc(osc.Path,0),
                    _=>new Osc(osc.Path,level)};
                await socket.SendAsync(reply.Encode(),msg.RemoteEndPoint,stop.Token);
            }
        }
        var server=Serve();
        try
        {
            var bus=await StageBus.Open(mixer,folder.FullName,2,stop.Token,port);
            await bus.Adjust(3,.3f,stop.Token);
            Assert.Equal(-11,BandLevels.Db(bus.Level(2)),3);
            Assert.Equal(1,writes);
        }
        finally
        {
            stop.Cancel();
            try{await server;}catch(OperationCanceledException){}
            folder.Delete(true);
        }
    }
}
