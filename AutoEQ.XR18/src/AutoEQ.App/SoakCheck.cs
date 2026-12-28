using AutoEQ.Audio;
using AutoEQ.XR18;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace AutoEQ.App;

internal static class SoakCheck
{
    public static async Task<int> Run(string[] args)
    {
        if(args.Length!=2 || args[1] is not ("smoke" or "8" or "12"))return 2;
        var duration=args[1]=="smoke"?TimeSpan.FromSeconds(15):TimeSpan.FromHours(int.Parse(args[1]));
        using var stop=new CancellationTokenSource();
        using var udp=new UdpClient(new IPEndPoint(IPAddress.Loopback,0));
        var peer=new Xr18Connection(((IPEndPoint)udp.Client.LocalEndPoint!).Port);
        var clock=Stopwatch.StartNew();
        long blocks=0,late=0;
        int losses=0,recoveries=0;
        double maxMs=0;
        using var process=Process.GetCurrentProcess();
        void Log(string state)
        {
            process.Refresh();
            Console.WriteLine(JsonSerializer.Serialize(new{state,utc=DateTime.UtcNow,seconds=clock.Elapsed.TotalSeconds,
                blocks,late,maxMs,cpuSeconds=process.TotalProcessorTime.TotalSeconds,ram=process.WorkingSet64,
                allocated=GC.GetTotalAllocatedBytes(),losses,recoveries}));
        }
        async Task Respond()
        {
            var reply=new Osc("/xinfo","127.0.0.1","Bench","XR18","1.20").Encode();
            int lastDrop=-1;
            while(true)
            {
                var packet=await udp.ReceiveAsync(stop.Token);
                if(Osc.Decode(packet.Buffer).Path!="/xinfo")continue;
                int hour=(int)clock.Elapsed.TotalHours;
                if(clock.Elapsed.TotalSeconds>=4 && hour!=lastDrop){lastDrop=hour;continue;}
                await udp.SendAsync(reply,packet.RemoteEndPoint,stop.Token);
            }
        }
        async Task Watch()
        {
            AutoEQ.Domain.Mixer? previous=null;
            bool offline=false;
            await foreach(var e in peer.WatchAsync(IPAddress.Loopback,stop.Token))
            {
                if(e.Device==null && previous!=null && !offline)
                {
                    if(Xr18Connection.WriteBlock(previous)==null)throw new IOException("Old session still writable");
                    offline=true;Interlocked.Increment(ref losses);
                }
                if(e.Device==null)continue;
                if(offline)
                {
                    if(ReferenceEquals(previous,e.Device) || Xr18Connection.WriteBlock(e.Device)!=null)
                        throw new IOException("Invalid replacement session");
                    offline=false;Interlocked.Increment(ref recoveries);
                }
                previous=e.Device;
            }
        }
        var server=Respond();
        var watcher=Watch();
        try
        {
            var renderer=new SoundcheckRenderer();
            var mix=new SoundcheckMix(new(),Enumerable.Range(0,16).Select(_=>new ChannelProcessing()).ToArray(),
                _=>.5f,(_,_)=>0,.1,16);
            var gain=new GainMonitor();
            var input=new float[480*18];
            var output=new float[960];
            for(int i=0;i<input.Length;i++)input[i]=(float)(.02*Math.Sin((i/18)*(i%18+1)*Math.PI/240));
            Log("running");
            long next=0;
            while(clock.Elapsed<duration)
            {
                if(server.IsCompleted)await server;
                if(watcher.IsCompleted)await watcher;
                long start=Stopwatch.GetTimestamp();
                gain.Add(input,18);
                renderer.Render(input,18,output,mix,true);
                if(!double.IsFinite(renderer.MainPeak) || renderer.MainPeak<=0)throw new IOException("Invalid audio");
                double ms=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                if(ms>10)late++;
                maxMs=Math.Max(maxMs,ms);
                blocks++;
                next+=10;
                if(blocks%6000==0)Log("running");
                long delay=next-clock.ElapsedMilliseconds;
                if(delay>0)await Task.Delay((int)delay);
                if(delay< -2000)throw new IOException("Audio workload behind schedule");
            }
            if(losses<1 || recoveries!=losses)throw new IOException("Reconnect incomplete");
            Log("complete");
            return 0;
        }
        catch(Exception ex){Log("failed");Console.Error.WriteLine(ex);return 1;}
        finally
        {
            stop.Cancel();
            try{await Task.WhenAll(server,watcher);}catch(OperationCanceledException){}
        }
    }
}
