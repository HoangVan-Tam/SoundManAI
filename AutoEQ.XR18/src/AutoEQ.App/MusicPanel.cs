using AutoEQ.Audio;
using AutoEQ.Application;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ScottPlot.Avalonia;

namespace AutoEQ.App;

internal sealed class MusicPanel : StackPanel
{
    private readonly CoreAudioCapture capture;
    private readonly ComboBox device=new(){Width=360}, reference=Port(15), mic=Port(16);
    private readonly ComboBox view=new(){ ItemsSource=new[]{"Biên độ (dB)","Pha (°)","Độ tương quan"},SelectedIndex=0 };
    private readonly TextBox delay=new(){Text="0",Width=75};
    private readonly Button scan=new(){Content="Quét lại USB"}, start=new(){Content="Phân tích nhạc"},
        demo=new(){Content="Thử mô phỏng"}, stop=new(){Content="Dừng • Esc",Background=Brushes.DarkRed},
        save=new(){Content="Giữ mốc"}, clear=new(){Content="Xóa mốc"};
    private readonly TextBlock status=Label(""), levels=Label(""), note=Label(""), result=Label("");
    private readonly AvaPlot graph=new(){Height=290};
    private CancellationTokenSource? active;
    private MusicTrace? latest,baseline;
    public event Action<bool>? Busy;
    private readonly AssistantPanel assistant;
    public void Stop()=>active?.Cancel();

    private static ComboBox Port(int n)=>new(){ItemsSource=Enumerable.Range(1,18).ToArray(),SelectedIndex=n-1,Width=70};
    private static TextBlock Label(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
    private static WrapPanel Row(params Control[] items)
    {
        var row=new WrapPanel();
        foreach(var item in items)
        {
            item.Margin=new Thickness(0,0,10,3);
            item.VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center;
            row.Children.Add(item);
        }
        return row;
    }

    public MusicPanel(CoreAudioCapture capture, AssistantPanel assistant)
    {
        this.capture=capture;
        this.assistant=assistant;
        Spacing=9;
        Children.Add(new TextBlock{Text="NHẠC ĐANG PHÁT    /    HAI NGÕ THU    •    KHÔNG PHÁT ÂM    •    KHÔNG GHI EQ",
            FontSize=17,Foreground=Brushes.Turquoise});
        Children.Add(Label("Chọn bản sao nhạc trước xử lý loa và mic đo trên cùng XR18. Tách mic khỏi các đường phát. Bù trễ chỉ dùng trong phân tích."));
        Children.Add(Row(device,scan,Label("Tham chiếu USB"),reference,Label("Mic USB"),mic,Label("Bù trễ (ms)"),delay));
        Children.Add(Row(start,demo,stop));
        Children.Add(status);
        levels.FontSize=17;
        Children.Add(levels);
        Children.Add(note);
        Children.Add(Row(view,save,clear,Label("Xanh ngọc • hiện tại      Vàng • mốc      Đỏ • tương quan thấp")));
        Children.Add(graph);
        Children.Add(result);
        Children.Add(Label("Chỉ đọc biên độ và pha ở các ô có độ tương quan ≥ 0,80. Khoảng trống là thiếu dữ liệu. Thay đổi nguồn, vị trí mic hoặc độ lợi có thể làm kết quả khác đi."));
        graph.UserInputProcessor.Disable();
        var plot=graph.Plot;
        plot.FigureBackground.Color=ScottPlot.Color.FromHex("#202020");
        plot.DataBackground.Color=ScottPlot.Color.FromHex("#101820");
        plot.Axes.Color(ScottPlot.Color.FromHex("#B7C8D4"));
        plot.Grid.MajorLineColor=ScottPlot.Color.FromHex("#2B3945");
        double[] ticks=[20,50,100,200,500,1000,2000,5000,10000,20000];
        plot.Axes.Bottom.SetTicks(ticks.Select(Math.Log10).ToArray(),["20","50","100","200","500","1k","2k","5k","10k","20k"]);
        plot.XLabel("Tần số (Hz)");
        scan.Click+=(_,_)=>Scan();
        device.SelectionChanged+=(_,_)=>Enable();
        reference.SelectionChanged+=(_,_)=>Enable();
        mic.SelectionChanged+=(_,_)=>Enable();
        view.SelectionChanged+=(_,_)=>Draw();
        start.Click+=async (_,_)=>await Run(false);
        demo.Click+=async (_,_)=>await Run(true);
        stop.Click+=(_,_)=>Stop();
        save.Click+=(_,_)=>{baseline=latest;assistant.SetMark(latest);Draw();};
        clear.Click+=(_,_)=>{baseline=null;assistant.SetMark(null);Draw();};
        Scan();
        Draw();
    }

    private void Enable()
    {
        bool idle=active==null;
        device.IsEnabled=scan.IsEnabled=reference.IsEnabled=mic.IsEnabled=delay.IsEnabled=demo.IsEnabled=idle;
        start.IsEnabled=idle && device.SelectedItem is UsbDevice;
        stop.IsEnabled=!idle;
        save.IsEnabled=!idle && latest?.Accepted>0;
        clear.IsEnabled=baseline!=null;
    }

    private void Scan()
    {
        device.ItemsSource=null;
        try
        {
            var list=capture.Discover().Where(CoreAudioCapture.IsXr18).ToArray();
            device.ItemsSource=list;
            device.SelectedIndex=list.Length==1?0:-1;
            status.Text=list.Length==0?"Chưa thấy XR18 • thử mô phỏng để học cách đọc biểu đồ.":"Chọn đúng thiết bị và kiểm tra hai đường gửi trong X AIR Edit.";
        }
        catch(IOException ex){status.Text=ex.Message;}
        Enable();
    }

    private void Draw()
    {
        Enable();
        var plot=graph.Plot;
        plot.Clear();
        int mode=view.SelectedIndex;
        double Value(MusicBin b)=>mode switch {0=>b.Db,1=>b.Phase,_=>b.Coherence};
        double low=mode switch {0=>-40,1=>-185,_=>-.02};
        double high=mode switch {0=>20,1=>185,_=>1.04};
        void Trace(MusicTrace? trace,string color,bool valid)
        {
            if(trace==null) return;
            var bins=trace.Bins.Where(b=>b.Valid==valid).ToArray();
            if(bins.Length==0) return;
            var points=plot.Add.ScatterPoints(bins.Select(b=>Math.Log10(b.Hz)).ToArray(),bins.Select(Value).ToArray());
            points.MarkerSize=3;
            points.Color=ScottPlot.Color.FromHex(color);
            low=Math.Min(low,bins.Min(Value)-1);
            high=Math.Max(high,bins.Max(Value)+1);
        }
        Trace(baseline,"#FFB954",true);
        if(mode==2) Trace(latest,"#FF746D",false);
        Trace(latest,"#46DFCC",true);
        plot.YLabel(view.SelectedItem?.ToString()??"");
        plot.Axes.SetLimits(Math.Log10(20),Math.Log10(20000),mode==2?-.02:low,mode==2?1.04:high);
        graph.Refresh();
        result.Text=baseline==null?"Chưa có mốc • giữ mốc khi nhạc phủ đủ vùng cần xem.":"Đã giữ mốc trong phiên này.";
        if(latest==null || baseline==null) return;
        var changes=latest.Bins.Where(b=>b.Valid).Join(baseline.Bins.Where(b=>b.Valid),b=>b.Hz,b=>b.Hz,
            (a,b)=>a.Db-b.Db).Order().ToArray();
        result.Text=changes.Length==0?"Chưa có ô tin cậy chung với mốc.":
            $"So với mốc • {changes.Length} ô chung    /    Chênh lệch biên độ trung vị {(changes[changes.Length/2]+changes[(changes.Length-1)/2])/2:+0.0;-0.0;0.0} dB";
    }

    private void Update(MusicTrace trace)
    {
        latest=trace;
        assistant.Observe(trace);
        levels.Text=$"RMS tham chiếu  {trace.ReferenceRms:F1} dBFS       RMS mic  {trace.MicRms:F1} dBFS";
        note.Text=trace.Status;
        note.Foreground=trace.Accepted==0?Brushes.Gold:Brushes.Turquoise;
        Draw();
    }

    private async Task Run(bool simulation)
    {
        if(active!=null) return;
        var source=device.SelectedItem as UsbDevice;
        if(!simulation && source==null) return;
        using var cancel=new CancellationTokenSource();
        int a=simulation?15:reference.SelectedIndex+1,b=simulation?16:mic.SelectedIndex+1;
        MusicAnalyzer analyzer;
        try {analyzer=new(a,b,simulation?5:VietnameseUi.Number(delay.Text));}
        catch(Exception ex) when(ex is ArgumentException or FormatException){status.Text=ex.Message;return;}
        active=cancel;
        assistant.SetSession(simulation?"MÔ PHỎNG • thẻ Nhạc":$"USB {a} tham chiếu / USB {b} mic",simulation);
        Busy?.Invoke(true);
        Draw();
        status.Foreground=simulation?Brushes.Gold:Brushes.Turquoise;
        status.Text=simulation?"MÔ PHỎNG • không thu mic":$"Đang mở XR18 • tham chiếu USB {a}, mic USB {b}, bù {delay.Text} ms";
        try
        {
            if(simulation)
            {
                var generator=new MusicDemo();
                using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(50));
                while(await timer.WaitForNextTickAsync(cancel.Token))
                {
                    var trace=generator.Next(analyzer);
                    if(trace==null) continue;
                    var t=generator.Seconds%30;
                    string segment=t<10?"Nguồn ban đầu":t<20?"Đổi phổ nguồn, giữ nguyên đường truyền":"Giảm 6 dB trên đường mic";
                    status.Text=$"MÔ PHỎNG • {t:F1} / 30 giây • {segment} • bù sẵn 5 ms";
                    Update(trace);
                }
            }
            else
            {
                var report=new Progress<MusicTrace>(trace=>{
                    if(active!=cancel || cancel.IsCancellationRequested) return;
                    status.Text=$"ĐANG THU • USB {a} → tham chiếu    /    USB {b} → mic    /    Bù {delay.Text} ms    •    48 kHz";
                    Update(trace);
                });
                await capture.AnalyzeMusicAsync(source!,analyzer,report,cancel.Token);
            }
            status.Text="Phiên đã kết thúc.";
        }
        catch(OperationCanceledException) when(cancel.IsCancellationRequested)
        {status.Text=simulation?"Đã dừng mô phỏng.":"Đã dừng phân tích nhạc.";}
        catch(IOException ex){status.Text="Đã ngừng thu • "+ex.Message;status.Foreground=Brushes.Gold;}
        finally
        {
            active=null;
            assistant.SetSession(null,false);
            latest=baseline=null;
            levels.Text=note.Text="";
            Draw();
            Busy?.Invoke(false);
        }
    }
}
