using AutoEQ.Application;
using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using System.Threading.Channels;

namespace AutoEQ.App;

internal sealed partial class GroupPanel:StackPanel
{
    private static TextBlock Label(string s)=>new(){Text=s,TextWrapping=TextWrapping.Wrap};
    private static StackPanel Row(params Control[] controls)
    {
        var row=new StackPanel{Orientation=Avalonia.Layout.Orientation.Horizontal,Spacing=10};
        foreach(var c in controls){c.VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center;row.Children.Add(c);}
        return row;
    }
    private static ComboBox Box(string[] names,int index,int width)=>new(){ItemsSource=names,SelectedIndex=index,Width=width};
    private sealed class Line(int index)
    {
        public readonly ComboBox Mic=Box(Enumerable.Range(1,16).Select(i=>$"Mic {i:00}").ToArray(),index,110);
        public readonly ComboBox Usb=Box(Enumerable.Range(1,18).Select(i=>$"USB {i:00}").ToArray(),index,110);
        public readonly ComboBox Target=Box(["EQ chính mic này","Bus 1 • kiểm tra Sub","Bus 2","Bus 3","Bus 4","Bus 5","Bus 6"],index==1?2:0,185);
        public readonly TextBlock Meter=Label("Chưa nghe");
        public MicRoute Route=>new(Mic.SelectedIndex+1,Usb.SelectedIndex+1,Target.SelectedIndex);
    }
    private readonly List<Line> lines=[];
    private readonly ComboBox mode=Box(["Mô phỏng • hai đỉnh","Mô phỏng • trùng âm","XR18 thật"],0,210);
    private readonly ComboBox devices=new(){Width=300},inspect=new(){Width=205};
    private readonly Button scan=new(){Content="Quét USB"},add=new(){Content="+ Thêm mic"},remove=new(){Content="Bỏ dòng cuối"},
        preview=new(){Content="Kiểm tra nhóm"},close=new(){Content="Đóng phiên"},start=new(){Content="Bật chống hú"},
        stop=new(){Content="Dừng • Esc",Background=Brushes.DarkRed},restore=new(){Content="Trả EQ nhóm"},open=new(){Content="Mở EQ XR18"};
    private readonly CheckBox allow=new(),back=new(){Content="Đã dừng và xác nhận trả các đích đã ghi. Với XR18 thật, đã tắt tiếng loa."};
    private readonly TextBlock status=Label(""),review=Label(""),summary=Label(""),log=Label("");
    private readonly StackPanel rows=new(){Spacing=5};
    private readonly Queue<string> events=[];
    private readonly List<PracticeMixer> mocks=[];
    private readonly CoreAudioCapture capture;
    private Mixer? mixer,owner;
    private CancellationTokenSource? active;
    private GroupFeedback? group;
    private bool ended;
    private SpeakerPath[] paths=[];
    private bool Demo=>mode.SelectedIndex!=2;
    public event Action<bool>? Busy;
    public event Action? Writing;
    public event Action<SpeakerPath>? Navigate;

    public GroupPanel(CoreAudioCapture capture)
    {
        this.capture=capture;
        Spacing=9;
        Children.Add(new TextBlock{Text="CHỐNG HÚ NHIỀU MIC    /    1 dB MỖI ĐÍCH    •    Q 7,5    •    KHÔNG GHI MAIN LR",Foreground=Brushes.Turquoise,FontSize=18});
        Children.Add(Label("Chỉ ước đoán nguồn hú. Nếu nghe rít, hạ hoặc tắt đường gây hú tại bàn ngay. Esc không tắt loa và không trả EQ."));
        Children.Add(Row(Label("Chế độ"),mode,devices,scan,add,remove));
        Children.Add(Label("KÊNH MIC              NGUỒN NGHE        GHI EQ VÀO                                 MỨC MIC   /   NHẬN DIỆN"));
        Children.Add(rows);
        Children.Add(Row(preview,close,status));
        status.Foreground=Brushes.Gold;
        Children.Add(review);
        Children.Add(allow);
        Children.Add(Row(start,stop,summary));
        summary.Foreground=Brushes.Turquoise;
        Children.Add(Row(back,restore));
        Children.Add(Row(Label("Kiểm tra từng đích"),inspect,open));
        Children.Add(Label("NHẬT KÝ NHÓM    /    mới nhất ở trên"));
        Children.Add(log);
        HistoryControls();
        mode.SelectionChanged+=(_,_)=>{Reset();if(!Demo) Scan();};
        scan.Click+=(_,_)=>Scan();
        devices.SelectionChanged+=(_,_)=>Enable();
        add.Click+=(_,_)=>Append();
        remove.Click+=(_,_)=>{if(lines.Count>2){lines.RemoveAt(lines.Count-1);rows.Children.RemoveAt(rows.Children.Count-1);ClearInspection();}};
        preview.Click+=async (_,_)=>await Run("preview");
        start.Click+=async (_,_)=>await Run("start");
        stop.Click+=(_,_)=>Stop();
        close.Click+=(_,_)=>Reset();
        allow.IsCheckedChanged+=(_,_)=>Enable();
        back.IsCheckedChanged+=(_,_)=>Enable();
        restore.Click+=async (_,_)=>await Run("restore");
        open.Click+=(_,_)=>{if(inspect.SelectedIndex>=0) Navigate?.Invoke(paths[inspect.SelectedIndex]);};
        Append();Append();Reset();
    }
    private void Append()
    {
        if(lines.Count>=16)return;
        var line=new Line(lines.Count);
        line.Mic.SelectionChanged+=(_,_)=>ClearInspection();
        line.Usb.SelectionChanged+=(_,_)=>ClearInspection();
        line.Target.SelectionChanged+=(_,_)=>ClearInspection();
        lines.Add(line);
        rows.Children.Add(Row(line.Mic,line.Usb,line.Target,line.Meter));
        ClearInspection();
    }
    private void ClearInspection()
    {
        if(group!=null || active!=null)return;
        UpdateMics();
        paths=[];
        inspect.ItemsSource=null;
        Enable();
    }
    private void Scan()
    {
        devices.ItemsSource=null;
        try
        {
            var list=capture.Discover().Where(CoreAudioCapture.IsXr18).ToArray();
            devices.ItemsSource=list;
            devices.SelectedIndex=list.Length==1?0:-1;
            status.Text=list.Length==0?"Chưa thấy XR18 USB. Kiểm tra kết nối USB và mạng.":"Đối chiếu đúng XR18 qua USB và OSC.";
        }
        catch(Exception e){status.Text=e.Message;}
        Enable();
    }
    private void Enable()
    {
        bool idle=active==null,config=idle && group==null,same=Demo || owner!=null && mixer==owner;
        testMic.IsEnabled=config;
        check.IsEnabled=config && testMic.SelectedIndex>=0 && (Demo || devices.SelectedItem is UsbDevice);
        abort.IsEnabled=!idle && checking;
        second.IsEnabled=idle;
        compare.IsEnabled=saveDiff.IsEnabled=idle && reports.SelectedItem!=null && second.SelectedItem!=null && !Equals(reports.SelectedItem,second.SelectedItem);
        save.IsEnabled=config && store!=null;
        load.IsEnabled=config && saved.SelectedItem!=null;
        groupName.IsEnabled=saved.IsEnabled=config;
        listen.IsEnabled=config && (Demo || devices.SelectedItem is UsbDevice);
        reports.IsEnabled=idle;
        show.IsEnabled=export.IsEnabled=idle && reports.SelectedItem!=null;
        rows.IsEnabled=mode.IsEnabled=config;
        add.IsEnabled=config && lines.Count<16;
        remove.IsEnabled=config && lines.Count>2;
        scan.IsEnabled=devices.IsEnabled=config && !Demo;
        preview.IsEnabled=config && (Demo || mixer!=null && devices.SelectedItem is UsbDevice);
        close.IsEnabled=idle && group!=null;
        allow.IsEnabled=idle && group!=null && same && !ended;
        start.IsEnabled=allow.IsEnabled && allow.IsChecked==true;
        stop.IsEnabled=!idle;
        back.IsEnabled=idle && same && ended && group?.Changed.Any()==true;
        restore.IsEnabled=back.IsEnabled && back.IsChecked==true;
        inspect.IsEnabled=open.IsEnabled=idle && paths.Length>0;
    }
    private void DisposeMocks(){foreach(var m in mocks)m.Dispose();mocks.Clear();}
    private void Reset()
    {
        if(active!=null)return;
        group?.Stop();group=null;owner=null;ended=false;
        DisposeMocks();
        ClearCheck();
        timeline.Clear();events.Clear();
        inspect.ItemsSource=null;paths=[];
        allow.IsChecked=back.IsChecked=false;
        allow.Content=Demo?"Cho phép cắt trong mô phỏng.":"Tôi đã lưu cảnh, kiểm tra từng mic, USB, Bus và cho phép tự cắt 1 dB trên mỗi đích đã duyệt.";
        status.Text=Demo?"Mô phỏng không phát tiếng, không gửi OSC.":"XR18 thật • so khớp độ lợi và định tuyến trước khi duyệt.";
        review.Text="Chọn 2–16 mic và USB riêng biệt. EQ mic có thể ảnh hưởng nhiều loa. EQ Bus tác động cả bản phối monitor.";
        log.Text=summary.Text="";
        foreach(var l in lines)l.Meter.Text="Chưa nghe";
        Enable();
    }
    public void Connect(Mixer? m)
    {
        if(m==mixer)return;
        mixer=m;
        if(!Demo){Stop();Leave();Enable();}
    }
    public void Leave()
    {
        allow.IsChecked=back.IsChecked=false;
        if(!ended && active==null)Reset();
    }
    public void Stop()=>active?.Cancel();
    public void Shutdown(){Stop();if(active==null)DisposeMocks();}
    private void Log(string s)
    {
        var entry=$"{DateTime.Now:HH:mm:ss}    {s}";
        if(timeline.Count>=2048)timeline.RemoveAt(0);
        timeline.Add(entry);
        events.Enqueue(entry);
        if(events.Count>36)events.Dequeue();
        log.Text=string.Join("\n",events.Reverse());
    }
    private void Summary()
    {
        var changed=group!.Changed.Select(p=>p.Destination()).ToArray();
        summary.Text=changed.Length==0?"Chưa có đích đã ghi":$"Đã cắt {changed.Length}/{paths.Length} • "+string.Join(", ",changed);
    }
    private async Task Run(string op)
    {
        if(active!=null || op=="start" && !start.IsEnabled || op=="restore" && !restore.IsEnabled)return;
        using var cancel=new CancellationTokenSource();
        var token=cancel.Token;
        active=cancel;Busy?.Invoke(true);Enable();
        var routes=lines.Select(l=>l.Route).ToArray();
        listening=op=="listen";
        if(listening || op=="start"){timeline.Clear();events.Clear();log.Text="";history.Text="";}
        try
        {
            if(listening)
            {
                MicRoute.Validate(routes);
                status.Text="CHỈ NGHE • không gửi lệnh EQ";
                summary.Text="Chưa ghi • không cần duyệt";
                Log("Chỉ nghe • "+mode.SelectedItem);
                await Monitor(routes,null,token);
                status.Text="Đã nghe xong mẫu • không ghi EQ.";
                Log(status.Text);return;
            }
            if(op=="preview")
            {
                events.Clear();timeline.Clear();log.Text=summary.Text="";
                foreach(var line in lines)line.Meter.Text="Chưa nghe";
                DisposeMocks();
                MicRoute.Validate(routes);
                paths=routes.Select(r=>r.Path).Distinct().ToArray();
                inspect.ItemsSource=paths.Select(p=>p.Destination()).ToArray();
                inspect.SelectedIndex=0;
                if(!Demo)
                {
                    owner=mixer??throw new IOException("Chưa kết nối OSC.");
                    CoreAudioCapture.Check((UsbDevice)devices.SelectedItem!);
                }
                EqController Create(SpeakerPath p)
                {
                    if(!Demo)return new(owner!,p);
                    var mock=new PracticeMixer(p);mocks.Add(mock);return mock.Controller;
                }
                status.Text="Đang đối chiếu từng EQ…";
                var ready=await GroupFeedback.Preview(routes,Create,token);
                token.ThrowIfCancellationRequested();
                group=ready;
                status.Text=(Demo?"MÔ PHỎNG":$"{owner!.Name} • {owner.Address}")+$" • tối đa {paths.Length} đích • chưa ghi";
                review.Text=string.Join("     |     ",routes.Select(r=>$"Mic {r.Mic:00} / USB {r.Usb:00} → {group.Describe(r.Path)}"));
                return;
            }
            if(group==null)return;
            if(op=="restore")
            {
                if(!Demo)Writing?.Invoke();
                await group.Restore(back.IsChecked==true,Log,token);
                status.Text="Đã trả các đích được xác minh. Kiểm tra riêng lệnh ghi dở.";
                return;
            }
            await group.Arm(allow.IsChecked==true,token);
            status.Text="Đang nghe đồng thời • cần hơn mic khác ít nhất 6 dB";
            Log(Demo?"Mô phỏng • không gửi OSC":"Đã bật nhóm XR18");
            await Monitor(routes,group,token);
            status.Text=group.Complete?"Đã dừng • đủ hạn mức từng đích.":"Kết thúc mẫu • giữ nguyên đích chưa đủ bằng chứng.";
            Log(status.Text);
        }
        catch(Exception ex)
        {
            status.Text=ex is OperationCanceledException?"Đã dừng tác vụ.":ex.Message;
            Log(status.Text);
            if(!Demo && op!="preview" && !listening)Log("Kiểm tra từng đích trong EQ XR18. Phục hồi riêng giao dịch dở.");
        }
        finally
        {
            if(op=="start"){group?.Stop();ended=true;}
            if(group!=null && ended)Summary();
            allow.IsChecked=back.IsChecked=false;
            if(op!="preview")Archive(op,routes);
            listening=false;
            active=null;Enable();Busy?.Invoke(false);
        }
    }

    private async Task Monitor(MicRoute[] routes,GroupFeedback? run,CancellationToken cancellation)
    {
        using var stream=CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        var token=stream.Token;
        var queue=Channel.CreateBounded<(MeterReading[] batch,long time)>(6);
        var engine=new FeedbackArray(routes.Length);
        bool same=mode.SelectedIndex==1;
        var samples=routes.Select((_,i)=>new FeedbackDemo(i>1,i>1?4000:i==0 || same?1000:2500)).ToArray();
        async Task Listen()
        {
            try
            {
                await capture.ListenArrayAsync((UsbDevice)devices.SelectedItem!,routes.Select(r=>r.Usb).ToArray(),batch=>{
                    if(!queue.Writer.TryWrite((batch,Environment.TickCount64)))throw new IOException("Xử lý chậm. Dừng để tránh ghi theo âm cũ.");
                },token).ConfigureAwait(false);
            }
            finally{queue.Writer.TryComplete();stream.Cancel();}
        }
        var reader=Demo?Task.CompletedTask:Listen();
        var pending=new List<Task>();
        var notified=new HashSet<int>();
        try
        {
            for(int n=0;run?.Complete!=true;n++)
            {
                MeterReading[] frames;
                if(Demo)
                {
                    if(n>=60)break;
                    await Task.Delay(75,token);
                    frames=samples.Select(s=>s.Next()).ToArray();
                }
                else
                {
                    var item=await queue.Reader.ReadAsync(token);
                    if(Environment.TickCount64-item.time>250)throw new IOException("Dữ liệu đã trễ. Dừng nhóm.");
                    frames=item.batch;
                }
                foreach(var task in pending.Where(t=>t.IsCompleted).ToArray())
                {
                    await task;
                    pending.Remove(task);
                    Summary();
                }
                token.ThrowIfCancellationRequested();
                var batch=engine.Observe(frames);
                var hits=new Dictionary<int,double>();
                for(int i=0;i<batch.Length;i++)
                {
                    var e=batch[i];
                    var r=routes[i];
                    string message=e.Ambiguous?"Chưa phân biệt • giữ nguyên":e.Reading.State switch
                    {
                        FeedbackState.Rising=>$"Nghi hú • chênh {e.Margin:F1} dB",
                        FeedbackState.Harmonic=>"Có họa âm • bỏ qua",
                        FeedbackState.Quiet=>"Mic nhỏ",
                        _=>"Đang nghe"
                    };
                    if(run?.Used(r.Path)==true)message="Đích đã cắt • khóa";
                    else if(e.Trigger)
                    {
                        hits.Add(r.Mic,e.Reading.Hz);
                    }
                    if(e.Ambiguous && notified.Add(i))Log($"Mic {r.Mic:00} • {e.Reading.Hz:F0} Hz • chưa đủ chênh lệch, giữ nguyên.");
                    lines[i].Meter.Text=$"{e.Peak:F1} dBFS    •    {e.Reading.Hz:F0} Hz    •    {message}";
                }
                if(hits.Count==0)continue;
                foreach(var hit in hits)Log($"Nghi Mic {hit.Key:00} • {hit.Value:F0} Hz"+(run==null?" • chỉ nghe, giữ nguyên":""));
                if(run==null)continue;
                if(!Demo)Writing?.Invoke();
                pending.Add(run.Apply(hits,Log,token));
            }
            await Task.WhenAll(pending);
            token.ThrowIfCancellationRequested();
        }
        finally
        {
            stream.Cancel();
            try {await Task.WhenAll(pending);}
            finally {try{await reader;}catch(OperationCanceledException) when(token.IsCancellationRequested){}}
        }
    }
}
