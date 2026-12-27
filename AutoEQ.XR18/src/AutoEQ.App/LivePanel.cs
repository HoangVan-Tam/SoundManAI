using AutoEQ.Application;
using AutoEQ.Audio;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed class LivePanel : StackPanel
{
    private readonly IAudioCapture input;
    private readonly ComboBox devices = new() { Width=390 };
    private readonly ComboBox port = new() { ItemsSource=Enumerable.Range(1,18).Select(n=>$"USB {n}").ToArray(), SelectedIndex=15 };
    private readonly Button scan = new() { Content="Quét lại USB" };
    private readonly Button start = new() { Content="Bắt đầu Live" };
    private readonly Button demo = new() { Content="Thử mô phỏng" };
    private readonly Button stop = new() { Content="Dừng • Esc", Background=Brushes.DarkRed };
    private readonly Button learn = new() { Content="Lấy mốc thử âm • 10 giây" };
    private readonly Button clear = new() { Content="Xóa mốc" };
    private readonly TextBlock status=Label(), levels=Label(), warning=Label(), reference=Label(), history=Label();
    private readonly AnalyzerPanel graph=new(true);
    private readonly TextBlock[] changes=LiveMonitor.Labels.Select(_=>Label("—")).ToArray();
    private readonly ProgressBar meter=new() { Minimum=-80,Maximum=0,Height=9,Value=-80 };
    private LiveMonitor monitor=new();
    private CancellationTokenSource? session;
    private int channel;
    private bool simulated;
    private double nextGraph;
    public event Action<bool>? Busy;
    public void Stop() => session?.Cancel();

    private static TextBlock Label(string text="") => new() { Text=text, TextWrapping=TextWrapping.Wrap };
    private static WrapPanel Row(params Control[] items)
    {
        var panel=new WrapPanel();
        foreach(var c in items) { c.Margin=new Thickness(0,0,10,4); panel.Children.Add(c); }
        return panel;
    }
    public LivePanel(IAudioCapture capture)
    {
        input=capture;
        Spacing=8;
        Children.Add(new TextBlock {Text="LIVE    /    CHỈ GIÁM SÁT     •     KHÔNG PHÁT ÂM     •     KHÔNG GHI EQ",Foreground=Brushes.Turquoise,FontSize=17});
        Children.Add(Row(devices,scan,port,start,demo,stop));
        Children.Add(status);
        levels.FontSize=18;
        Children.Add(levels);
        Children.Add(meter);
        Children.Add(warning);
        Children.Add(graph);
        Children.Add(Row(learn,clear,reference));
        Children.Add(Label("Tỷ trọng năng lượng so với mốc • thay đổi theo cả nội dung đang phát và âm học phòng"));
        Children.Add(Row(changes.Select((v,i)=>{
            v.FontSize=17;
            return new Border { Width=152,Padding=new Thickness(10,5),Background=Brushes.DarkSlateGray,
                Child=new StackPanel { Children={ Label(LiveMonitor.Labels[i]),v } } };
        }).ToArray()));
        Children.Add(Label("NHẬT KÝ    /    6 SỰ KIỆN GẦN NHẤT    •    THỜI GIAN TỪ ĐẦU PHIÊN"));
        Children.Add(history);
        devices.SelectionChanged+=(_,_)=>Enable();
        scan.Click+=(_,_)=>Scan();
        start.Click+=async (_,_)=>await Run(false);
        demo.Click+=async (_,_)=>await Run(true);
        stop.Click+=(_,_)=>Stop();
        learn.Click+=(_,_)=>{monitor.StartReference(); ShowReference();};
        clear.Click+=(_,_)=>{monitor.ClearReference(); ShowReference();};
        Reset();
        Scan();
    }

    private void Scan()
    {
        devices.ItemsSource=null;
        try
        {
            var list=input.Discover().Where(CoreAudioCapture.IsXr18).ToArray();
            devices.ItemsSource=list;
            devices.SelectedIndex=list.Length==1?0:-1;
            status.Text=list.Length==0?"Chưa thấy XR18 • có thể thử mô phỏng không cần thiết bị.":"Chọn XR18 và cổng thu mic đã kiểm tra trong X AIR Edit.";
        }
        catch(IOException ex) { status.Text=ex.Message; }
        Enable();
    }

    private void Enable()
    {
        bool idle=session==null;
        scan.IsEnabled=devices.IsEnabled=port.IsEnabled=demo.IsEnabled=idle;
        start.IsEnabled=idle && devices.SelectedItem is UsbDevice && port.SelectedIndex>=0;
        stop.IsEnabled=!idle;
        learn.IsEnabled=!idle && !monitor.Learning && monitor.Seconds>0;
        clear.IsEnabled=!idle && (monitor.Learning || monitor.HasReference);
    }

    private void Reset()
    {
        monitor=new();
        nextGraph=0;
        levels.Text="RMS   —      Đỉnh   —      Cao nhất   —      Chạm ngưỡng   —";
        warning.Text="Đỉnh hẹp kéo dài chỉ là dấu hiệu cần kiểm tra, chưa đủ để kết luận có tiếng hú.";
        warning.Foreground=Brushes.LightGray;
        meter.Value=-80;
        history.Text="Chưa có sự kiện.";
        graph.Draw(null,false);
        ShowReference();
    }

    private void ShowReference()
    {
        reference.Text=monitor.Learning?$"Đang lấy mốc {monitor.ReferenceSeconds:F1}/10 giây • bỏ qua khoảng lặng":
            monitor.HasReference?"Đã có mốc • chỉ dùng trong phiên này":"Chưa có mốc • chọn đoạn âm ổn định";
        for(int i=0;i<changes.Length;i++)
        {
            var delta=monitor.Difference(i);
            changes[i].Text=delta?.ToString("+0.0;-0.0;0.0")+" dB";
            if (delta==null) changes[i].Text="—";
            changes[i].Foreground=Math.Abs(delta??0)>=3?Brushes.Gold:Brushes.White;
        }
        Enable();
    }

    private void Update(MeterReading reading)
    {
        monitor.Add(reading,channel);
        double peak=reading.Peaks[channel-1];
        var elapsed=TimeSpan.FromSeconds(monitor.Seconds);
        status.Text=(simulated?"MÔ PHỎNG • dữ liệu nhân tạo, không thu mic":$"ĐANG THU • USB {channel}")+
            $"    /    {elapsed:hh\\:mm\\:ss}    /    48 kHz    •    FFT 8192    •    200 ms";
        levels.Text=$"RMS  {reading.Rms:F1}     Đỉnh  {peak:F1}     Cao nhất  {monitor.Highest:F1} dBFS     •     Mẫu chạm ngưỡng  {reading.Clips}";
        meter.Value=Math.Clamp(peak,-80,0);
        meter.Foreground=peak>=-3?Brushes.OrangeRed:Brushes.Turquoise;
        warning.Text=monitor.Warning==""?"Đang theo dõi • chưa có cảnh báo hiện tại":monitor.Warning;
        warning.Foreground=monitor.Warning==""?Brushes.LightGray:Brushes.Gold;
        if (monitor.Seconds<nextGraph) return;
        nextGraph=monitor.Seconds+.12;
        graph.Draw(reading.Spectrum,true);
        history.Text=monitor.History.Any()?string.Join(Environment.NewLine,monitor.History):"Chưa có sự kiện.";
        ShowReference();
    }

    private async Task Run(bool simulation)
    {
        if (session!=null) return;
        var source=devices.SelectedItem as UsbDevice;
        if(!simulation && source==null) return;
        using var cancel=new CancellationTokenSource();
        session=cancel;
        simulated=simulation;
        channel=simulation?1:port.SelectedIndex+1;
        Busy?.Invoke(true);
        Reset();
        status.Foreground=simulation?Brushes.Gold:Brushes.Turquoise;
        status.Text=simulation?"MÔ PHỎNG • không phát âm":"Đang mở ngõ thu XR18…";
        try
        {
            if(simulation)
            {
                var generator=new LiveDemo();
                using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(50));
                while(await timer.WaitForNextTickAsync(cancel.Token)) Update(generator.Next());
            }
            else
            {
                var progress=new Progress<MeterReading>(reading=>{
                    if (session==cancel && !cancel.IsCancellationRequested) Update(reading);
                });
                await input.MonitorAsync(source!,channel,new SpectrumAnalyzer(8192,.2,0),progress,cancel.Token);
            }
            status.Text="Phiên thu đã kết thúc.";
        }
        catch(OperationCanceledException) when(cancel.IsCancellationRequested)
        { status.Text=simulation?"Đã dừng mô phỏng.":"Đã dừng Live."; }
        catch(IOException ex) { status.Text="Đã ngừng thu • "+ex.Message; status.Foreground=Brushes.Gold; }
        finally
        {
            session=null;
            monitor.ClearReference();
            ShowReference();
            levels.Text="Đã dừng • số liệu và nhật ký bên dưới thuộc phiên vừa kết thúc.";
            meter.Value=-80;
            warning.Text=monitor.Seconds>0?$"Đỉnh cao nhất {monitor.Highest:F1} dBFS":"Chưa nhận được dữ liệu.";
            graph.Draw(null,false);
            Busy?.Invoke(false);
        }
    }
}
