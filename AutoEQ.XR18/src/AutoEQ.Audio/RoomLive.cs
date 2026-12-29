using AutoEQ.Application;
using AutoEQ.Domain;
using System.Threading.Channels;
namespace AutoEQ.Audio;

public sealed record RoomRoute(int Mic,int Mix,int Delay,int[] Channels)
{
    public void Validate()
    {
        if(Mic is <1 or >18 || Mix is <1 or >18 || Delay is <0 or >100 ||
           Channels.Length==0 || Channels.Any(i=>i is <1 or >16) ||
           Channels.Append(Mic).Append(Mix).Distinct().Count()!=Channels.Length+2)
            throw new IOException("Chọn CH 1–16 riêng biệt, trùng số USB nguồn. Dành hai cổng khác nhau cho RTA và Main.");
    }
}
public sealed record RoomRow(BandSource Source,InstrumentVote Vote,int Points,Dynamics Stats,VoiceSample? Voice=null)
{
    public SignalFault Fault {get;init;}
    public bool EndsQuiet {get;init;}
}
public sealed record RoomFrame(double Main,double Rta,int Valid,RoomRow[] Rows,double MainPeak,double RtaPeak)
{
    public string PhaseHint {get;init;}="";
    public RoomReading? Acoustics {get;init;}
    public FxAcoustics? Environment {get;init;}
}
public static class RoomFusion
{
    public const int Frames=192000;
    private static double Median(IEnumerable<double> data)=>data.Order().ElementAt(data.Count()/2);
    public static RoomFrame Measure(float[] data,RoomRoute route,Func<float[],InstrumentVote> predict,
        Instrument[] roles,CancellationToken token,IReadOnlyDictionary<int,(VoiceSample sample,VoiceSpace space)>? singers=null)
    {
        route.Validate();
        if(data.Length!=Frames*18 || roles.Length!=route.Channels.Length)throw new IOException("Thiếu khung đo.");
        var room=new MusicAnalyzer(route.Mix,route.Mic,route.Delay).Add(data)!;
        var bins=room.Bins.Where(b=>b.Valid && b.Hz is >=100 and <=10000).ToArray();
        bool reliable=room.Windows>=12 && room.ReferenceRms>=-60 && room.MicRms>=-65 &&
            bins.Length>=100 && bins.Select(b=>(int)Math.Log2(b.Hz)).Distinct().Count()>=4;
        double baseline=reliable?Median(bins.Select(b=>b.Db)):0;
        var rows=new List<RoomRow>();
        var probes=new Dictionary<int,float[]>();
        string phaseHint="";
        var mono=new float[Frames];
        foreach(int ch in route.Channels)
        {
            token.ThrowIfCancellationRequested();
            double sum=0,peak=0;
            for(int i=0;i<Frames;i++)
            {
                float x=mono[i]=data[i*18+ch-1];
                sum+=x*x;peak=Math.Max(peak,Math.Abs(x));
            }
            double level=10*Math.Log10(Math.Max(1e-12,sum/Frames));
            var vote=level>=-55?predict(mono):new InstrumentVote(Instrument.Unknown,0);
            var role=roles[rows.Count];
            if(role==Instrument.Unknown)role=vote.Kind;
            VoiceSample? voice=null;
            VoicePlan? plan=null;
            if(singers!=null && singers.TryGetValue(ch,out var singer))
            {
                voice=VoiceAnalyzer.Measure(mono,token);
                plan=new(singer.sample.Issue,singer.space,voice.Pitch>0 && singer.sample.Issue==voice.Issue,
                    voice.Crest>=8,false);
            }
            double excess=0;
            int points=0;
            if(reliable && level>=-55 && role!=Instrument.Unknown)
            {
                var trace=new MusicAnalyzer(ch,route.Mix).Add(data)!;
                var hz=plan==null?role.Tone().Hz:VoicePlan.Target(plan.Focus).Hz;
                var common=trace.Bins.Where(b=>b.Coherence>=.35 && b.Hz>=hz*.8 && b.Hz<=hz*1.25)
                    .Join(bins,x=>x.Hz,y=>y.Hz,(_,y)=>y.Db).ToArray();
                points=common.Length;
                if(points>=8)excess=Median(common)-baseline;
                if(plan!=null)plan=plan with{RoomBusy=excess>=3 || points<8,Confirmed=points>=8 && plan.Confirmed};
            }
            if(role is Instrument.Lead or Instrument.Backing or Instrument.Speech)
            {
                var probe=mono.AsSpan(Frames-1024);
                foreach(var (other,signal) in probes)
                    if(MicOffset.Find(signal,probe) is {} lag)
                        phaseHint=$"Kiểm tra pha CH {other:00}/{ch:00} • trễ tương đối {lag.Delay} mẫu"+(lag.Inverted?" • ngược cực":"");
                probes[ch]=probe.ToArray();
            }
            double ending=0;
            for(int i=Frames-24000;i<Frames;i++)ending+=mono[i]*mono[i];
            rows.Add(new(new(ch,role,level,20*Math.Log10(Math.Max(1e-6,peak)),excess){Voice=plan},vote,points,Dynamics.Measure(mono),voice){EndsQuiet=ending<24000*1e-5,Fault=SignalInspection.Inspect(mono,true)});
        }
        double Peak(int port)
        {
            double peak=1e-6;
            for(int i=port-1;i<data.Length;i+=18)peak=Math.Max(peak,Math.Abs(data[i]));
            return 20*Math.Log10(peak);
        }
        var env=reliable?FxAnalysis.Analyze(data,route):null;
        return new(room.ReferenceRms,room.MicRms,reliable?bins.Length:0,rows.ToArray(),Peak(route.Mix),Peak(route.Mic))
        {PhaseHint=phaseHint,Environment=env,Acoustics=reliable?RoomReading.From(bins,env?.Tail):null};
    }
}

public sealed partial class CoreAudioCapture
{
    public async Task ListenRoom(UsbDevice device,RoomRoute route,Func<float[],CancellationToken,Task<bool>> handle,CancellationToken token,Action<bool>? reportReserve=null,
        RoomWatch? watch=null,Func<RoomAlarm,CancellationToken,Task>? respond=null,Action<double[]>? levels=null,int[]? monitorPorts=null,GainMonitor? gain=null,Action<float[],int>? record=null)
    {
        route.Validate();Check(device);
        if(!IsXr18(device))throw new IOException("Cần XR18 USB.");
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(token);
        if((watch==null)!=(respond==null))throw new ArgumentException("Thiếu xử lý cảnh báo.");
        var gate=new object(); CancellationTokenSource? active=null;
        bool paused=false;int epoch=0,pos=0;
        var queue=Channel.CreateBounded<(float[]? audio,RoomAlarm? alert,int epoch)>(8);
        void Alarm(RoomAlarm hit)
        {
            lock(gate){paused=!hit.Resume;pos=0;epoch++;active?.Cancel();}
            if(!queue.Writer.TryWrite((null,hit,epoch)))throw new IOException("Cảnh báo dồn dập. Hạ loa ngay.");
        }
        var meter=new LevelMeter(route.Mic);
        var detector=new FeedbackDetector();
        var spectrum=new SpectrumAnalyzer(4096,0,0);
        var ports=route.Channels.Append(route.Mic).Append(route.Mix).Concat(monitorPorts??[]).Distinct().ToArray();
        if(ports.Any(n=>n is <1 or >18))throw new IOException("Kiểm tra đường USB Monitor.");
        float[] buffer=new float[RoomFusion.Frames*18],spare=new float[RoomFusion.Frames*18];
        int processing=0;bool roomWarned=false;
        async Task Produce()
        {
            try
            {
                await ReadInput(device,(samples,n)=>{
                    var span=samples.AsSpan(0,n*18);
                    record?.Invoke(samples,n);
                    gain?.Add(span,18,route.Channels);
                    meter.Add(span);spectrum.Add(span,18,route.Mic-1);
                    if(meter.Frames>=2400)
                    {
                        var f=meter.Finish(0) with{Spectrum=spectrum.Snapshot()};
                        if(f.Invalid>0)throw new IOException("Mẫu USB không hợp lệ. Dừng đo.");
                        levels?.Invoke(f.Peaks);
                        gain?.ObserveMain(f.Peaks[route.Mix-1]);
                        int hot=ports.MaxBy(p=>f.Peaks[p-1]);
                        if(f.Peaks[hot-1]>=-3)
                        {
                            string name=hot==route.Mix?"Main LR":hot==route.Mic?"RTA":
                                route.Channels.Contains(hot)?$"CH {hot:00}":$"Monitor USB {hot:00}";
                            throw new IOException($"{name} • quá tải {f.Peaks[hot-1]:F1} dBFS. Đã dừng, kiểm tra mức đầu vào.");
                        }
                        reportReserve?.Invoke(ports.All(p=>f.Peaks[p-1]<=-12));
                        var warning=detector.Add(f,route.Mic);
                        if(gain!=null)gain.FeedbackHint=detector.EarlyWarning?
                            $"RTA • Nguy cơ hú {warning.Hz:F0} Hz • tăng {warning.Growth:F1} dB":"";
                        if(watch?.Adaptive!=true && warning.State==FeedbackState.Rising && !roomWarned)
                        {
                            if(watch==null)throw new IOException("Nghi hú. Hạ đường gây hú tại bàn ngay.");
                            roomWarned=true;Alarm(new([],"RTA nghi hú • chưa xác định nguồn",Environment.TickCount64));
                        }
                    }
                    int startEpoch=epoch;
                    if(watch!=null)watch.Feed(span,Alarm);
                    if(paused || epoch!=startEpoch)return;
                    while(span.Length>0)
                    {
                        int size=Math.Min(buffer.Length-pos,span.Length);
                        span[..size].CopyTo(buffer.AsSpan(pos));pos+=size;span=span[size..];
                        if(pos!=buffer.Length)continue;
                        if(Interlocked.Exchange(ref processing,1)!=0 || !queue.Writer.TryWrite((buffer,null,epoch)))
                            throw new IOException("Xử lý chậm. Giảm số kênh và thử lại.");
                        // processing is cleared only after the consumer releases the previous block.
                        (buffer,spare)=(spare,buffer);pos=0;
                    }
                },stop.Token);
            }
            catch(OperationCanceledException) when(stop.IsCancellationRequested){}
            finally{queue.Writer.TryComplete();stop.Cancel();}
        }
        var task=Produce();
        try
        {
            await foreach(var (samples,alarm,generation) in queue.Reader.ReadAllAsync(stop.Token))
            {
                if(alarm!=null)
                {
                    if(Environment.TickCount64-alarm.Time>500)throw new IOException("Cảnh báo trễ, không ghi EQ. Kiểm tra loa ngay.");
                    await respond!(alarm,stop.Token);
                    continue;
                }
                using var mix=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                lock(gate)
                {
                    if(generation!=epoch){Interlocked.Exchange(ref processing,0);continue;}
                    active=mix;
                }
                try{if(!await handle(samples!,mix.Token))break;}
                catch(OperationCanceledException) when(mix.IsCancellationRequested && !stop.IsCancellationRequested)
                {
                    // The alarm now owns the stream. The desk rejects writes if a transaction was interrupted.
                    if(watch==null)throw;
                }
                finally{lock(gate)active=null;Interlocked.Exchange(ref processing,0);}
            }
        }
        finally{stop.Cancel();await task;}
    }
}
