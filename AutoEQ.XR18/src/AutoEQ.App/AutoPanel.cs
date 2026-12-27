using AutoEQ.Application;
using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.DSP;
using AutoEQ.XR18;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using System.Threading.Channels;

namespace AutoEQ.App;

internal sealed partial class AutoPanel : StackPanel
{
    private readonly CoreAudioCapture capture;
    private readonly ComboBox mode=new(){ItemsSource=new[]{"Mô phỏng nhanh","XR18 • Main LR"},SelectedIndex=0};
    private readonly ComboBox devices=new(){Width=320},reference=Port(15),mic=Port(16);
    private readonly ComboBox target=new(){ItemsSource=new[]{"Phẳng","Dốc −0,5 dB/quãng tám","Mốc đầu phiên"},SelectedIndex=0};
    private readonly ComboBox limit=new(){ItemsSource=new[]{"1 dB • 2 bước","2 dB • 4 bước","3 dB • 6 bước"},SelectedIndex=0};
    private readonly TextBox delay=new(){Text="0",Width=65};
    private readonly Button scan=new(){Content="Quét lại USB"},preview=new(){Content="Kiểm tra và xem trước"},
        start=new(){Content="Bật tự động"},stop=new(){Content="Dừng • Esc",Background=Brushes.DarkRed},
        restore=new(){Content="Trả EQ đầu phiên"},close=new(){Content="Đóng phiên"},recovery=new(){Content="Mở EQ XR18"};
    private readonly CheckBox consent=new(),returnConsent=new(){Content="Đã kiểm tra đúng thiết bị và tắt tiếng loa để hoàn nguyên."};
    private readonly TextBlock status=Label(""),state=Label(""),level=Label(""),review=Label(""),log=Label(""),summary=Label("");
    private readonly ProgressBar progress=new(){Minimum=0,Maximum=9,Height=9,Foreground=Brushes.Turquoise};
    private readonly Queue<string> entries=new();
    private CancellationTokenSource? active;
    private Mixer? mixer,owner;
    private EqController.AutoSession? session;
    private PracticeMixer? practice;
    private bool ended;
    private readonly ComboBox route=new(){ItemsSource=MixerEqPanel.Routes.Where(p=>p!=SpeakerPath.AuxStereo).Select(p=>p.Destination()).ToArray(),SelectedIndex=0,Width=190};
    public SpeakerPath Destination=>anti?MixerEqPanel.Routes[route.SelectedIndex]:SpeakerPath.MainLR;
    private readonly TextBlock scope=Label("");
    private readonly bool anti;
    private int Budget=>(anti?1:2)*(limit.SelectedIndex+1);
    private bool Demo=>mode.SelectedIndex==0;
    private static ComboBox Port(int index)=>new(){ItemsSource=Enumerable.Range(1,18).ToArray(),SelectedIndex=index-1,Width=70};
    private static TextBlock Label(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
    private static WrapPanel Row(params Control[] controls)
    {
        var row=new WrapPanel();
        foreach(var c in controls)
        {
            c.VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center;
            c.Margin=new Thickness(0,0,10,4);
            row.Children.Add(c);
        }
        return row;
    }
    public event Action<bool>? Busy;
    public event Action? Writing,Navigate;
    public void Stop()=>active?.Cancel();
    public void Connect(Mixer? value)
    {
        if(mixer==value) return;
        mixer=value;
        if(!Demo)
        {
            consent.IsChecked=returnConsent.IsChecked=false;
            if(active!=null) Stop();
            if(session!=null && !ended && active==null) Close();
            Enable();
        }
    }
    public void Leave()
    {
        consent.IsChecked=returnConsent.IsChecked=false;
        if(!ended && active==null) Close();
    }
    public void Shutdown()
    {
        Stop();
        if(active==null) practice?.Dispose();
    }

    public AutoPanel(CoreAudioCapture input,bool anti=false)
    {
        this.anti=anti;
        capture=input;
        Spacing=9;
        if(anti)
        {
            mode.ItemsSource=new[]{"Mô phỏng nhanh","XR18 thật"};
            mode.SelectedIndex=0;
            limit.ItemsSource=new[]{"1 dB • 1 dải","2 dB • 2 dải"};
            limit.SelectedIndex=0;
            progress.Maximum=3;
            Children.Add(new TextBlock{Text="TỰ ĐỘNG CHỐNG HÚ    /    MỘT ĐÍCH MỖI PHIÊN    •    1 dB MỖI DẢI    •    Q 7,5",FontSize=18,Foreground=Brushes.Turquoise});
            Children.Add(Label("Mic USB là nguồn nghe. Chọn riêng nơi ghi EQ. Nếu nghe hú, hạ hoặc tắt đường gây hú ngay tại bàn. Esc không tắt loa và không trả EQ."));
            Children.Add(Row(Label("Chế độ"),mode,devices,scan,Label("Mic USB"),mic));
            Children.Add(Row(Label("Ghi EQ vào"),route,Label("Giới hạn phiên"),limit,preview,close,recovery));
            scope.Foreground=Brushes.Turquoise;
            Children.Add(scope);
            route.SelectionChanged+=(_,_)=>{if(route.SelectedIndex>=0) Close();};
        }
        else
        {
            Children.Add(new TextBlock{Text="LIVE AUTO EQ    /    CHỈ CẮT MAIN LR    •    0,5 dB MỖI BƯỚC",FontSize=18,Foreground=Brushes.Turquoise});
            Children.Add(Label("Tối đa 3 dải PEQ trống, 2 dB mỗi dải. Không tăng mức. Khi nghi hú, xử lý ngay tại bàn trộn. Dừng không tắt loa và không tự hoàn nguyên."));
            Children.Add(Row(Label("Chế độ"),mode,devices,scan,Label("Tham chiếu"),reference,Label("Mic"),mic,Label("Bù trễ (ms)"),delay));
            Children.Add(Row(Label("Mục tiêu"),target,Label("Tổng cắt"),limit,preview,close,recovery));
        }
        Children.Add(status);
        Children.Add(review);
        Children.Add(consent);
        Children.Add(Row(start,stop,state));
        Children.Add(progress);
        Children.Add(level);
        summary.FontSize=16;
        summary.Foreground=Brushes.Turquoise;
        Children.Add(summary);
        Children.Add(Row(returnConsent,restore));
        Children.Add(Label("NHẬT KÝ PHIÊN    /    sự kiện mới nhất ở trên"));
        Children.Add(log);
        mode.SelectionChanged+=(_,_)=>{Close();if(!Demo) Scan();};
        devices.SelectionChanged+=(_,_)=>Enable();
        consent.IsCheckedChanged+=(_,_)=>Enable();
        returnConsent.IsCheckedChanged+=(_,_)=>Enable();
        scan.Click+=(_,_)=>Scan();
        preview.Click+=async (_,_)=>await Execute("preview");
        start.Click+=async (_,_)=>await Execute("start");
        stop.Click+=(_,_)=>Stop();
        restore.Click+=async (_,_)=>await Execute("restore");
        close.Click+=(_,_)=>Close();
        recovery.Click+=(_,_)=>Navigate?.Invoke();
        Close();
    }

    private void Scan()
    {
        devices.ItemsSource=null;
        try
        {
            var list=capture.Discover().Where(CoreAudioCapture.IsXr18).ToArray();
            devices.ItemsSource=list;
            devices.SelectedIndex=list.Length==1?0:-1;
            status.Text=list.Length==0?"Không thấy XR18 qua USB. Kết nối USB và OSC trước khi xem trước.":"Kiểm tra đúng XR18 trên cả USB và mạng OSC.";
        }
        catch(IOException e){status.Text=e.Message;}
        Enable();
    }

    private void Close()
    {
        if(active!=null) return;
        session?.Stop();
        session=null;owner=null;ended=false;
        practice?.Dispose();practice=null;
        consent.IsChecked=returnConsent.IsChecked=false;
        entries.Clear();
        log.Text=summary.Text=state.Text=level.Text=review.Text="";
        progress.Value=0;
        status.Foreground=Brushes.Gold;
        status.Text=Demo?"MÔ PHỎNG • không mở mic, không phát âm, không gửi OSC. 9 đoạn trong khoảng 4,5 giây.":
            "XR18 THẬT • thay đổi toàn bộ LR sau khi bật. Chỉ dùng sau khi kiểm chứng định tuyến và thang đo ngoài giờ diễn.";
        if(anti && Demo) status.Text="MÔ PHỎNG • tín hiệu tổng hợp, không phát ra loa, không mở mic hoặc gửi OSC.";
        consent.Content=Demo?"Cho phép tự động cắt trong mô phỏng.":"Tôi đã sao lưu cảnh, xác minh đúng LR và cho phép tự ghi từng bước trong giới hạn trên.";
        if(anti)
        {
            var path=Destination;
            scope.Text=path.Destination()+"   /   "+(path.Channel()>0?
                "4 dải • ảnh hưởng các ngõ ra lấy tín hiệu sau EQ kênh. Kiểm tra đúng mic.":
                path.Bus()>0?"6 dải • ảnh hưởng toàn bộ bản phối của Bus. Xác minh Bus nối loa monitor, không phải Sub.":
                "6 dải • ảnh hưởng toàn bộ loa chính.");
            if(!Demo)
            {
                status.Text="XR18 THẬT • kiểm tra định tuyến trước khi duyệt. Khóa ghi khi ghép stereo.";
                consent.Content=$"Tôi đã lưu cảnh, kiểm tra nguồn USB, đường loa và cho phép tự cắt hú trên {path.Destination()}.";
            }
        }
        returnConsent.Content=Demo?"Xác nhận trả EQ mô phỏng về đầu phiên.":"Đã kiểm tra đúng thiết bị và tắt tiếng loa để hoàn nguyên.";
        Enable();
    }

    private void Enable()
    {
        bool idle=active==null,config=idle && session==null;
        route.IsEnabled=mode.IsEnabled=target.IsEnabled=limit.IsEnabled=config;
        scan.IsEnabled=devices.IsEnabled=reference.IsEnabled=mic.IsEnabled=delay.IsEnabled=config && !Demo;
        preview.IsEnabled=config && (Demo || mixer!=null && devices.SelectedItem is UsbDevice);
        stop.IsEnabled=!idle;
        close.IsEnabled=idle && session!=null;
        recovery.IsEnabled=idle;
        bool same=Demo || owner!=null && owner==mixer;
        consent.IsEnabled=idle && same && session!=null && !ended;
        start.IsEnabled=consent.IsEnabled && consent.IsChecked==true;
        returnConsent.IsEnabled=idle && same && ended && session?.Steps>0;
        restore.IsEnabled=returnConsent.IsEnabled && returnConsent.IsChecked==true;
    }

    private void Log(string text)
    {
        entries.Enqueue($"{DateTime.Now:HH:mm:ss}    {text}");
        if(entries.Count>8) entries.Dequeue();
        log.Text=string.Join(Environment.NewLine,entries.Reverse());
    }

    private async Task Execute(string op)
    {
        if(active!=null) return;
        if(op=="start" && !start.IsEnabled || op=="restore" && !restore.IsEnabled) return;
        using var cancel=new CancellationTokenSource();
        active=cancel;
        var token=cancel.Token;
        Busy?.Invoke(true);
        Enable();
        try
        {
            if(op=="preview")
            {
                EqController desk;
                if(Demo)
                {
                    practice?.Dispose();
                    practice=new(Destination);
                    desk=practice.Controller;
                }
                else
                {
                    if(devices.SelectedItem is not UsbDevice usb || mixer==null) throw new IOException("Chọn XR18 và kết nối OSC.");
                    CoreAudioCapture.Check(usb);
                    if(!anti) _=new MusicAnalyzer(reference.SelectedIndex+1,mic.SelectedIndex+1,VietnameseUi.Number(delay.Text));
                    owner=mixer;
                    desk=new(owner,Destination);
                }
                state.Text=$"Đang đọc hai lượt • {Destination.Destination()}…";
                var prepared=await desk.PreviewAutoAsync(Budget,token,anti);
                token.ThrowIfCancellationRequested();
                session=prepared;
                string identity=Demo?"MÔ PHỎNG":$"{owner!.Name}   {owner.Address}   {owner.Firmware}";
                identity+=" • "+Destination.Destination();
                review.Text=$"{identity}   /   {(anti?(Demo?"Chống hú mẫu":$"Mic USB {mic.SelectedIndex+1}"):target.SelectedItem)}   /   tối đa {Budget*(anti?1:.5):F1} dB cho cả phiên\n"+MixerEqPanel.Describe(session.Initial);
                state.Text="Chưa ghi • kiểm tra EQ đầu phiên trước khi duyệt.";
                return;
            }
            if(session==null) return;
            if(op=="restore")
            {
                if(!Demo) Writing?.Invoke();
                await session.RestoreAsync(returnConsent.IsChecked==true,token);
                state.Text="Đã xác minh EQ đầu phiên.";
                summary.Text="Đã hoàn nguyên.";
                Log(state.Text);
                return;
            }
            await session.ArmAsync(consent.IsChecked==true,token);
            Log($"Bắt đầu • {Destination.Destination()} • "+(Demo?"mô phỏng":$"USB {mic.SelectedIndex+1}"));
            if(anti) await AntiFeedback(session,token);
            else if(Demo) await Simulate(session,token);
            else await Monitor(session,cancel);
            state.Text="Đã dừng tự động • đạt giới hạn phiên.";
            Log(state.Text);
        }
        catch(Exception e)
        {
            state.Text=e is OperationCanceledException?"Đã dừng tác vụ.":e.Message;
            if(!Demo && op!="preview") state.Text+=" Kiểm tra EQ XR18 và Phục hồi nếu ghi dở.";
            Log(state.Text);
        }
        finally
        {
            if(op=="start" && session!=null){session.Stop();ended=true;}
            consent.IsChecked=returnConsent.IsChecked=false;
            active=null;
            Enable();
            Busy?.Invoke(false);
        }
    }

    private async Task Simulate(EqController.AutoSession run,CancellationToken token)
    {
        var goal=(AdvisorTarget)target.SelectedIndex;
        var reference=EqAdvisor.Example(0,0).Select(s=>s with {Db=-9}).ToArray();
        var engine=new AutoDecision(goal,reference);
        for(int i=0;run.Steps<Budget;i++)
        {
            await Task.Delay(500,token);
            var filters=run.Cuts.Select(PeakingBiquad.Create).ToArray();
            var input=EqAdvisor.Example(i%3,0).Select(s=>s with {Db=s.Db+filters.Sum(f=>f.Db(s.Hz))}).ToArray();
            level.Text="Dữ liệu mẫu • đỉnh 250 Hz và 2,83 kHz • hõm gần 100 Hz • mốc mẫu phẳng";
            await Evaluate(run,engine,input,token);
        }
    }

    private async Task Evaluate(EqController.AutoSession run,AutoDecision engine,AdvisorSample[] data,CancellationToken token)
    {
        var candidate=engine.Observe(data);
        progress.Value=engine.Count;
        state.Text=$"{engine.Count}/9 đoạn • {engine.Reason}";
        if(candidate==null) return;
        token.ThrowIfCancellationRequested();
        state.Text=$"Đang xác minh bước {run.Steps+1} • {candidate.Hz:F1} Hz";
        if(!Demo) Writing?.Invoke();
        var actual=await run.CutAsync(candidate,token);
        Log($"Bước {run.Steps}/{Budget} • {actual.Hz:F1} Hz • mức dải hiện tại {actual.Gain:F1} dB • Q {actual.Q:F2} • đã đọc lại");
        summary.Text=$"Đã cắt {run.Cuts.Sum(f=>-f.Gain):F1} / {Budget*.5:F1} dB    •    "+
            string.Join("    |    ",run.Cuts.Select(f=>$"{f.Hz:F0} Hz   {f.Gain:F1} dB"));
    }

    private async Task Monitor(EqController.AutoSession run,CancellationTokenSource cancel)
    {
        var usb=(UsbDevice)devices.SelectedItem!;
        var goal=(AdvisorTarget)target.SelectedIndex;
        int a=reference.SelectedIndex+1,b=mic.SelectedIndex+1;
        double ms=VietnameseUi.Number(delay.Text);
        using var stream=CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
        var token=stream.Token;
        var queue=Channel.CreateBounded<(MusicTrace trace,long time)>(24);
        async Task Pump()
        {
            try
            {
                await capture.MonitorAutoAsync(usb,a,b,ms,trace=>{
                    if(!queue.Writer.TryWrite((trace,Environment.TickCount64)))
                        throw new IOException("Dữ liệu bị chậm, dừng tự động.");
                },token);
            }
            finally {queue.Writer.TryComplete();stream.Cancel();}
        }
        var reader=Pump();
        try
        {
            AutoDecision? engine=goal==AdvisorTarget.Reference?null:new(goal);
            int skip=0;
            state.Text="Chờ tín hiệu hai kênh…";
            while(run.Steps<Budget && await queue.Reader.WaitToReadAsync(token))
            {
                token.ThrowIfCancellationRequested();
                if(!queue.Reader.TryRead(out var next)) continue;
                if(Environment.TickCount64-next.time>1000) throw new IOException("Dữ liệu quá cũ, đã dừng.");
                var trace=next.trace;
                level.Text=$"Tham chiếu USB {a}  {trace.ReferenceRms:F1} dBFS    •    Mic USB {b}  {trace.MicRms:F1} dBFS    •    {trace.Status}";
                if(trace.Windows<MusicAnalyzer.MaxWindows || trace.Accepted==0)
                {
                    skip=0;
                    engine?.Reset("Chờ dữ liệu");
                    progress.Value=0;
                    state.Text="Chưa đủ dữ liệu • giữ nguyên";
                    continue;
                }
                if(skip>0){skip--;continue;}
                skip=MusicAnalyzer.MaxWindows;
                var data=trace.Bins.Where(p=>p.Valid).Select(p=>new AdvisorSample(p.Hz,p.Db,p.Coherence)).ToArray();
                if(engine==null)
                {
                    if(EqAdvisor.Analyze([data,data,data],AdvisorTarget.Flat).Coverage<32)
                    {state.Text="Chưa đủ độ phủ để giữ mốc.";continue;}
                    engine=new(goal,data);
                    Log("Đã giữ mốc đầu phiên.");
                    continue;
                }
                int previous=run.Steps;
                await Evaluate(run,engine,data,token);
                if(run.Steps!=previous)
                {
                    while(queue.Reader.TryRead(out _)){}
                    skip=MusicAnalyzer.MaxWindows;
                }
            }
        }
        finally
        {
            stream.Cancel();
            try {await reader;} catch(OperationCanceledException) when(token.IsCancellationRequested){}
        }
    }
}
