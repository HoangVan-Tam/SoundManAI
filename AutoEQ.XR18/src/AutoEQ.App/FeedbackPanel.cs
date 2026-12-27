using AutoEQ.Application;
using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.DSP;
using AutoEQ.XR18;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed class FeedbackPanel : StackPanel
{
    private readonly IAudioCapture capture;
    private readonly ComboBox device=new(){Width=335}, port=new(){ItemsSource=Enumerable.Range(1,18).Select(i=>$"USB {i}").ToArray(),SelectedIndex=15},
        example=new(){ItemsSource=new[]{"Đỉnh tăng nhanh","Âm có họa âm"},SelectedIndex=0},
        depth=new(){ItemsSource=new[]{"−1 dB","−2 dB","−3 dB"},SelectedIndex=1};
    private readonly Button scan=new(){Content="Quét lại USB"}, start=new(){Content="Theo dõi mic"},
        demo=new(){Content="Thử mô phỏng"}, stop=new(){Content="Dừng • Esc",Background=Brushes.DarkRed},
        dismiss=new(){Content="Bỏ cảnh báo"}, prepare=new(){Content="Xem trước LR"},
        commit=new(){Content="Xác nhận cắt LR"}, recover=new(){Content="Mở EQ XR18"};
    private readonly CheckBox consent=new(){Content="Xác nhận sau khi kiểm tra bản xem trước."};
    private readonly TextBlock status=Label(""), signal=Label(""), alert=Label(""), candidate=Label(""), detail=Label("");
    private readonly AnalyzerPanel plot=new(true);
    private FeedbackDetector detector=new();
    private CancellationTokenSource? active;
    private Mixer? deviceIdentity, owner;
    private EqController? controller;
    private EqReview? review;
    private bool simulation, monitoring, demoReady;
    private int channel;
    private double elapsed,nextGraph;
    public event Action<bool>? Busy;
    public event Action? Writing, Navigate;
    private static TextBlock Label(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
    private static WrapPanel Row(params Control[] controls)
    {
        var row=new WrapPanel();
        foreach(var c in controls)
        {
            c.VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center;
            c.Margin=new Thickness(0,0,9,3);
            row.Children.Add(c);
        }
        return row;
    }

    public FeedbackPanel(IAudioCapture capture)
    {
        this.capture=capture;
        Spacing=8;
        Children.Add(new TextBlock{Text="CHỐNG HÚ    /    CẢNH BÁO + PEQ CÓ DUYỆT    •    KHÔNG TỰ TẮT LOA",Foreground=Brushes.Turquoise,FontSize=17});
        var warning=Label("Nếu nghe hú, hạ hoặc tắt ngay đường mic gây hú trên bàn trộn. Không chờ phần mềm. Dừng • Esc chỉ dừng tác vụ ứng dụng.");
        warning.Foreground=Brushes.Gold;
        Children.Add(warning);
        Children.Add(Row(device,scan,port,start,example,demo,stop));
        Children.Add(status);
        Children.Add(signal);
        alert.FontSize=16;
        Children.Add(alert);
        Children.Add(plot);
        Children.Add(candidate);
        Children.Add(Row(dismiss,Label("Mức cắt"),depth,prepare,recover));
        Children.Add(detail);
        Children.Add(Row(consent,commit));
        device.SelectionChanged+=(_,_)=>Invalidate();
        port.SelectionChanged+=(_,_)=>Invalidate();
        example.SelectionChanged+=(_,_)=>Invalidate();
        depth.SelectionChanged+=(_,_)=>ClearPlan();
        consent.IsCheckedChanged+=(_,_)=>Enable();
        scan.Click+=(_,_)=>Scan();
        start.Click+=async (_,_)=>await Run(false);
        demo.Click+=async (_,_)=>await Run(true);
        stop.Click+=(_,_)=>Stop();
        dismiss.Click+=(_,_)=>{Invalidate();alert.Text="Đã bỏ cảnh báo. Đỉnh tăng mới vẫn được theo dõi.";};
        prepare.Click+=async (_,_)=>await Process(false);
        commit.Click+=async (_,_)=>await Process(true);
        recover.Click+=(_,_)=>Navigate?.Invoke();
        Scan();
    }

    public void Stop()=>active?.Cancel();
    public void Connect(Mixer? mixer)
    {
        if(deviceIdentity==mixer) return;
        deviceIdentity=mixer;
        if(!simulation)
        {
            if(!monitoring) Stop();
            owner=null;
            ClearPlan();
        }
    }

    public void Leave()
    {
        if(active==null) Invalidate();
    }

    private void Invalidate()
    {
        detector.Dismiss();
        candidate.Text="";
        ClearPlan();
        if(active==null)
        {
            plot.Draw(null,false);
            signal.Text=alert.Text="";
        }
    }

    private void ClearPlan()
    {
        review=null;
        controller=null;
        demoReady=false;
        consent.IsChecked=false;
        detail.Text="";
        Enable();
    }

    private void Enable()
    {
        bool idle=active==null;
        bool available=detector.Candidate!=null;
        scan.IsEnabled=device.IsEnabled=port.IsEnabled=example.IsEnabled=demo.IsEnabled=recover.IsEnabled=idle;
        start.IsEnabled=idle && device.SelectedItem is UsbDevice;
        stop.IsEnabled=!idle;
        dismiss.IsEnabled=available && (idle || monitoring);
        depth.IsEnabled=idle && available;
        prepare.IsEnabled=idle && available && (simulation || owner!=null && owner==deviceIdentity);
        bool ready=idle && (simulation?demoReady:review!=null && owner==deviceIdentity && owner!=null);
        consent.IsEnabled=ready;
        commit.IsEnabled=ready && consent.IsChecked==true;
    }

    private void Scan()
    {
        Invalidate();
        device.ItemsSource=null;
        try
        {
            var list=capture.Discover().Where(CoreAudioCapture.IsXr18).ToArray();
            device.ItemsSource=list;
            device.SelectedIndex=list.Length==1?0:-1;
            status.Text=list.Length==0?"Chưa thấy XR18 • có thể thử mô phỏng không phát tiếng.":"Kiểm tra đúng mic USB và kết nối đúng XR18 trước khi theo dõi.";
        }
        catch(IOException e){status.Text=e.Message;}
        Enable();
    }

    private void Update(MeterReading reading)
    {
        elapsed+=reading.Frames/48000d;
        var r=detector.Add(reading,channel);
        signal.Text=$"{elapsed:F1} giây    •    RMS {reading.Rms:F1} dBFS    •    Đỉnh {reading.Peaks[channel-1]:F1} dBFS    •    {detector.Events} lần nghi hú";
        alert.Foreground=r.State is FeedbackState.Rising or FeedbackState.Overload?Brushes.OrangeRed:Brushes.Turquoise;
        alert.Text=r.State switch
        {
            FeedbackState.Rising=>$"NGHI HÚ • {r.Hz:F1} Hz • tăng {r.Growth:F1} dB • kiểm tra và hạ đường gây hú ngay.",
            FeedbackState.Sustained=>$"Đỉnh kéo dài {r.Hz:F1} Hz • chưa đủ dấu hiệu tăng nhanh.",
            FeedbackState.Tracking=>$"Đang theo dõi {r.Hz:F1} Hz • nổi {r.Contrast:F1} dB so với lân cận.",
            FeedbackState.Harmonic=>$"Có họa âm quanh {r.Hz:F1} Hz • có thể là giọng hoặc nhạc cụ. Không tạo đề xuất mới.",
            FeedbackState.Quiet=>"Tín hiệu rất nhỏ. Kiểm tra cổng USB.",
            FeedbackState.Invalid=>"Dữ liệu không hợp lệ. Dừng và kiểm tra đường thu.",
            FeedbackState.Overload=>"Quá tải đầu vào. Kiểm tra độ lợi trước khi đánh giá.",
            _=>"Đang nghe • chưa thấy đỉnh hẹp nổi bật."
        };
        candidate.Text=detector.Candidate is {} c ?
            $"Đã giữ sự kiện {c.Hz:F1} Hz   •   nổi {c.Contrast:F1} dB   •   tăng {c.Growth:F1} dB trong {c.Seconds:F2} giây   •   Dừng thu để xem trước PEQ.":"";
        Enable();
        if(elapsed>=nextGraph){plot.Draw(reading.Spectrum,true);nextGraph=elapsed+.12;}
    }

    private async Task Run(bool simulated)
    {
        if(active!=null) return;
        var usb=device.SelectedItem as UsbDevice;
        if(!simulated && usb==null) return;
        simulation=simulated;
        owner=simulation?null:deviceIdentity;
        detector=new();
        Invalidate();
        using var cancel=new CancellationTokenSource();
        active=cancel;
        monitoring=true;
        Busy?.Invoke(true);
        elapsed=nextGraph=0;
        channel=simulation?1:port.SelectedIndex+1;
        prepare.Content=simulation?"Xem trước mô phỏng":"Xem trước LR";
        commit.Content=simulation?"Thử cắt mô phỏng":"Xác nhận cắt LR";
        consent.Content=simulation?"Tôi muốn thử bộ lọc trên tín hiệu giả lập.":"Tôi đã tắt tiếng loa, sao lưu cảnh, xác nhận đúng XR18 và đường gây hú đi qua LR.";
        status.Foreground=simulation?Brushes.Gold:Brushes.LightGray;
        status.Text=simulation?"MÔ PHỎNG • 4 giây • không mở mic, không ghi OSC":$"USB {channel} • chỉ thu • không tự chỉnh EQ";
        Enable();
        try
        {
            if(simulation)
            {
                var generator=new FeedbackDemo(example.SelectedIndex==1);
                using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(50));
                for(int i=0;i<80 && await timer.WaitForNextTickAsync(cancel.Token);i++) Update(generator.Next());
            }
            else
            {
                var report=new Progress<MeterReading>(r=>{if(active==cancel && !cancel.IsCancellationRequested) Update(r);});
                await capture.MonitorAsync(usb!,channel,new SpectrumAnalyzer(4096,0,0),report,cancel.Token);
            }
        }
        catch(OperationCanceledException) when(cancel.IsCancellationRequested) { }
        catch(IOException ex){Invalidate();status.Text=ex.Message;}
        finally
        {
            active=null;
            monitoring=false;
            status.Text+=" • đã dừng, phổ cuối được giữ lại";
            if(detector.Candidate!=null)
                alert.Text="Đã dừng theo dõi • xem lại sự kiện nghi hú bên dưới.";
            if(detector.Candidate is {} c)
                candidate.Text=$"Sự kiện đã giữ • {c.Hz:F1} Hz • tăng {c.Growth:F1} dB trong {c.Seconds:F2} giây. "+
                    (!simulation && owner==null?"Kết nối đúng XR18 rồi thu lại để xem trước.":"Kiểm tra nguyên nhân trước khi cắt.");
            Busy?.Invoke(false);
            Enable();
        }
    }

    private async Task Process(bool apply)
    {
        if(active!=null || detector.Candidate is not {} c) return;
        var desk=controller;
        var plan=review;
        bool approved=consent.IsChecked==true;
        if(apply && (!approved || (simulation?!demoReady:desk==null || plan==null))) return;
        ClearPlan();
        var f=FeedbackEq.Filter(c.Hz,depth.SelectedIndex+1);
        if(simulation)
        {
            demoReady=!apply;
            detail.Text=apply?$"MÔ PHỎNG • {c.Hz:F1} Hz • trước {c.Db:F1} dBFS → sau lọc {FilteredLevel(c,f):F1} dBFS. Không gửi OSC.":
                $"MÔ PHỎNG • PEQ {f.Hz:F1} Hz    {f.Gain:F1} dB    Q {f.Q:F1}. Không thay đổi bàn trộn.";
            Enable();
            return;
        }
        var identity=owner;
        if(identity==null || identity!=deviceIdentity) return;
        using var cancel=new CancellationTokenSource();
        active=cancel;
        Busy?.Invoke(true);
        Enable();
        detail.Text=apply?"Đang ghi và đọc lại EQ LR…":"Đang đọc EQ LR • chưa ghi thay đổi…";
        try
        {
            if(!apply)
            {
                var control=new EqController(identity,SpeakerPath.MainLR);
                var proposed=await FeedbackEq.PrepareAsync(control,c.Hz,depth.SelectedIndex+1,cancel.Token);
                cancel.Token.ThrowIfCancellationRequested();
                controller=control;
                review=proposed;
                detail.Text=$"{identity.Name} • {identity.Address} • Main LR, ảnh hưởng toàn bộ bản phối\nHiện tại • "+
                    MixerEqPanel.Describe(proposed.Before)+"\nMục tiêu • "+MixerEqPanel.Describe(proposed.Target);
            }
            else
            {
                Writing?.Invoke();
                var verified=await desk!.CommitAsync(plan!,true,cancel.Token);
                detector.Dismiss();
                candidate.Text="";
                detail.Text="Đã xác minh EQ LR. Kiểm tra lại âm thanh ở mức thấp. Hoàn tác trong EQ XR18.\n"+MixerEqPanel.Describe(verified);
            }
        }
        catch(Exception e)
        {
            ClearPlan();
            detail.Text=(e is OperationCanceledException?"Đã dừng.":e.Message)+
                (apply?" Giữ tắt tiếng. Đọc EQ LR và kiểm tra Phục hồi trong EQ XR18.":"");
        }
        finally
        {
            active=null;
            Busy?.Invoke(false);
            Enable();
        }
    }

    private static double FilteredLevel(FeedbackReading r,Peq f)
    {
        var b=PeakingBiquad.Create(f);
        double x1=0,x2=0,y1=0,y2=0,peak=0;
        for(int i=0;i<24000;i++)
        {
            double x=Math.Sin(2*Math.PI*i*r.Hz/48000);
            double y=b.B0*x+b.B1*x1+b.B2*x2-b.A1*y1-b.A2*y2;
            x2=x1;x1=x;y2=y1;y1=y;
            if(i>=12000) peak=Math.Max(peak,Math.Abs(y));
        }
        return r.Db+20*Math.Log10(peak);
    }
}
