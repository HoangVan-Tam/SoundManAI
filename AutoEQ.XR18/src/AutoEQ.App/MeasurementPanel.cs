using AutoEQ.Calibration;
using AutoEQ.Application;
using AutoEQ.Domain;
using AutoEQ.DSP;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ScottPlot.Avalonia;

namespace AutoEQ.App;

internal sealed record Run(UsbDevice Device, Routing Route, string Calibration, int Peak, Response Trace);

internal sealed class MeasurementModel(IMeasurementCapture capture)
{
    public readonly AlignmentSet Alignment = new();
    public readonly Dictionary<SpeakerPath,Run> Results = new();
    public CancellationTokenSource? Active { get; private set; }
    public event Action<string>? Changed;
    public async Task Execute(UsbDevice device, Routing route, string path, bool invert, int level)
    {
        if (Active != null) return;
        using var source = new CancellationTokenSource();
        Active = source;
        var token = source.Token;
        string status = "Đã dừng. Giữ nguyên kết quả trước đó.";
        try
        {
            Changed?.Invoke("Đang chuẩn bị nhiễu hồng…");
            route.Validate();
            var curve = path.Length == 0 ? [] : MeasurementDsp.Parse(await File.ReadAllLinesAsync(path,token),invert);
            var signal = await Task.Run(() => MeasurementDsp.PinkNoise(1816,level),token);
            token.ThrowIfCancellationRequested();
            Changed?.Invoke("Đang mở USB • chờ quyền truy cập mic");
            bool measuring = true;
            var progress = new Progress<int>(t =>
            {
                if (Active == source && measuring && !token.IsCancellationRequested)
                    Changed?.Invoke($"{route.Path.Vi()}   •   {(t<10 ? "Đo nền" : "Nhiễu hồng")}   {t/10.0:F1} / 11 s");
            });
            var pair = await capture.MeasureAsync(device,route,signal,progress,token);
            measuring = false;
            Changed?.Invoke("Đã ngừng phát • đang phân tích hai tín hiệu…");
            var captureResult=await Task.Run(()=>CalibrationWorkflow.AnalyzePair(device,route,level,curve,signal,pair,token),token);
            var trace=captureResult.Trace;
            token.ThrowIfCancellationRequested();
            int usable = trace.Bins.Count(b => b.Valid);
            if (usable < 3) throw new IOException("Không đủ ô tần số tin cậy. Kiểm tra tham chiếu, mic, cách ly và mức nhiễu nền.");
            Alignment.Add(captureResult);
            Results[route.Path] = new(device,route,path.Length == 0 ? "chưa hiệu chỉnh" :
                Path.GetFileName(path)+(invert ? " (đã trừ)" : " (đã cộng)"),level,trace);
            status = $"Đã đo {route.Path.Vi()} • {usable} ô hợp lệ • trung bình {trace.Windows} cửa sổ";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        { status = e.Message + " Giữ nguyên kết quả trước đó."; }
        finally { Active = null; Changed?.Invoke(status); }
    }
}

internal sealed class MeasurementPanel : StackPanel
{
    public Func<EqSettings,EqSettings,double,Setup> ReadSetup { get; }
    private readonly MeasurementModel vm;
    private readonly AvaPlot graph = new() { Height = 300 };
    private readonly ComboBox metric = new() { ItemsSource = new[] {"Biên độ (dB)", "Pha (°)", "Độ tương quan"}, SelectedIndex = 0 };
    private readonly TextBlock summary = new() { TextWrapping = TextWrapping.Wrap };
    public event Action<bool>? Busy;
    public event Action<Run>? Measured;
    public AlignmentSet Alignment => vm.Alignment;
    public event Action? AlignmentChanged;
    public void ClearAlignment()
    {
        Alignment.Clear();
        AlignmentChanged?.Invoke();
    }
    public void Stop() => vm.Active?.Cancel();

    public MeasurementPanel(IAudioCapture discovery, IMeasurementCapture capture)
    {
        vm = new(capture);
        Spacing = 10;
        static TextBlock Label(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
        static StackPanel Row(params Control[] items)
        {
            var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 12 };
            foreach (var item in items) row.Children.Add(item);
            return row;
        }
        static StackPanel Field(string name, Control control) => new() { Spacing = 4, Children = { Label(name),control } };
        static ComboBox Port(int selected) => new() { ItemsSource = Enumerable.Range(1,18).ToArray(), SelectedIndex = selected-1, Width=95 };
        var device = new ComboBox { Width = 430 };
        var scan = new Button { Content = "Quét lại USB" };
        var mic = Port(16);
        var reference = Port(0);
        var dry = new ComboBox { ItemsSource = new[]{"Tắt"}.Concat(Enumerable.Range(1,18).Select(i=>i.ToString())).ToArray(), SelectedIndex=0, Width=85 };
        var main = Port(0);
        var sub = Port(0);
        int[] levels = [-54,-48,-42,-36,-30];
        var level = new ComboBox { ItemsSource = levels, SelectedIndex = 0 };
        var file = new TextBox { Watermark = "Tệp hiệu chuẩn mic tùy chọn • Hz và dB", Width = 320 };
        var armed = new CheckBox { Content = "Tôi đã kiểm tra cách ly, phân tần, tham chiếu, loại mic khỏi đường phát và đặt mức phát thấp." };
        var browse = new Button { Content = "Chọn tệp" };
        browse.Click += async (_,_) =>
        {
            Disarm();
            var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(
                new FilePickerOpenOptions { Title = "Hiệu chuẩn mic", AllowMultiple = false });
            if (files.Count != 0) file.Text = files[0].TryGetLocalPath();
        };
        var sign = new ComboBox { ItemsSource = new[] {"Cộng mức hiệu chỉnh", "Trừ đáp tuyến mic"}, SelectedIndex=0 };
        var target = new ComboBox { ItemsSource = new[] {"Chỉ loa chính LR", "Chỉ loa siêu trầm • Bus 1", "Loa chính và loa siêu trầm"}, SelectedIndex = 0 };
        ReadSetup=(lr,bus,hz)=>
        {
            if (device.SelectedItem is not UsbDevice selected) throw new IOException("Chọn USB XR18 trong Đáp tuyến.");
            var path=file.Text?.Trim()??"";
            var curve=path.Length==0?[]:MeasurementDsp.Parse(File.ReadLines(path),sign.SelectedIndex==1);
            return new(selected,main.SelectedIndex+1,sub.SelectedIndex+1,dry.SelectedIndex,
                mic.SelectedIndex+1,reference.SelectedIndex+1,levels[level.SelectedIndex],curve,hz,lr,bus);
        };
        var controls = new StackPanel { Spacing=8, Children =
        {
            Label("USB sẽ phát âm thanh. Kiểm tra định tuyến trong X AIR Edit trước mỗi lần đo. Luôn để nút tắt tiếng vật lý trong tầm tay."),
            Row(device,scan),
            Row(Field("Mic vào",mic),Field("Tham chiếu vào",reference),Field("Chính ra",main),Field("Siêu trầm ra",sub),Field("Tham chiếu ra",dry),Field("Đỉnh dBFS",level)),
            Label("Để căn chỉnh, cố định ngõ tham chiếu ra và chỉ nối về ngõ tham chiếu vào. Tuyệt đối không đưa ra loa."),
            Row(file,browse,sign), target, armed
        }};
        var start = new Button { Content="Phát nhiễu hồng • 11 giây", IsEnabled=false };
        var stop = new Button { Content="DỪNG", Background=Brushes.DarkRed, IsEnabled=false };
        var status = Label("");
        status.Foreground = Brushes.Turquoise;
        Children.Add(controls);
        Children.Add(Row(start,stop));
        Children.Add(status);
        Children.Add(Row(metric,Label("Chính • xanh ngọc       Siêu trầm • vàng       Cả hai • tím")));
        Children.Add(graph);
        Children.Add(summary);
        void Disarm() => armed.IsChecked = false;
        void Scan()
        {
            Disarm();
            try
            {
                var list = discovery.Discover().Where(AutoEQ.Audio.CoreAudioCapture.IsXr18).ToArray();
                device.ItemsSource = list;
                device.SelectedIndex = list.Length==1 ? 0 : -1;
                status.Text = list.Length == 0 ? "Không thấy XR18 qua USB." : "Kiểm tra thiết bị USB đã chọn.";
            }
            catch (IOException e) { status.Text = e.Message; }
        }
        foreach (var box in new[] {device, mic, reference, main, sub, dry, level, sign, target})
            box.SelectionChanged += (_,_) => Disarm();
        void UpdateWarning()
        {
            bool both=target.SelectedIndex==2;
            armed.Content=both ? "Tôi đã kiểm tra hai đường loa, phân tần, cách ly tham chiếu và khoảng dự phòng khi phát chung." :
                "Tôi đã kiểm tra cách ly đường loa, phân tần, tham chiếu, loại mic khỏi đường phát và đặt mức phát thấp.";
            start.Content=both ? "Phát cả hai đường loa • 11 giây" : "Phát nhiễu hồng • 11 giây";
        }
        target.SelectionChanged+=(_,_)=>UpdateWarning();
        file.TextChanged += (_,_) => Disarm();
        armed.IsCheckedChanged += (_,_) => start.IsEnabled = armed.IsChecked == true && vm.Active == null;
        scan.Click += (_,_) => Scan();
        stop.Click += (_,_) => Stop();
        start.Click += async (_,_) =>
        {
            Disarm();
            if (device.SelectedItem is not UsbDevice selected) { status.Text = "Chọn XR18."; return; }
            var selectedPath=(SpeakerPath)target.SelectedIndex;
            if (dry.SelectedIndex>0 && (dry.SelectedIndex==main.SelectedIndex+1 || dry.SelectedIndex==sub.SelectedIndex+1))
            { status.Text = "Tách ngõ tham chiếu ra khỏi cả hai ngõ USB cấp cho loa."; return; }
            if (main.SelectedIndex == sub.SelectedIndex && main.SelectedIndex >= 0)
            { status.Text = "Chọn hai ngõ USB riêng cho loa chính và loa siêu trầm."; return; }
            var route = new Routing(selectedPath,(selectedPath==SpeakerPath.SubBus1 ? sub : main).SelectedIndex+1,
                reference.SelectedIndex+1,mic.SelectedIndex+1,
                selectedPath==SpeakerPath.Combined ? sub.SelectedIndex+1 : 0,dry.SelectedIndex);
            await vm.Execute(selected,route,file.Text?.Trim() ?? "",sign.SelectedIndex==1,levels[level.SelectedIndex]);
        };
        vm.Changed += message =>
        {
            bool busy = vm.Active != null;
            controls.IsEnabled = !busy;
            stop.IsEnabled = busy;
            Busy?.Invoke(busy);
            status.Text = message;
            if (!busy) { AlignmentChanged?.Invoke(); Draw(); foreach (var run in vm.Results.Values) Measured?.Invoke(run); }
        };
        metric.SelectionChanged += (_,_) => Draw();
        Scan();
        Draw();
    }

    private void Draw()
    {
        var plot = graph.Plot;
        plot.Clear();
        plot.FigureBackground.Color = ScottPlot.Color.FromHex("#202020");
        plot.DataBackground.Color = ScottPlot.Color.FromHex("#101820");
        plot.Axes.Color(ScottPlot.Color.FromHex("#B7C8D4"));
        plot.Grid.MajorLineColor = ScottPlot.Color.FromHex("#2B3945");
        double[] ticks = [20,50,100,200,500,1000,2000,5000,10000,20000];
        plot.Axes.Bottom.SetTicks(ticks.Select(Math.Log10).ToArray(),["20","50","100","200","500","1k","2k","5k","10k","20k"]);
        plot.XLabel("Tần số (Hz)");
        int mode = metric.SelectedIndex;
        plot.YLabel(metric.SelectedItem?.ToString() ?? "");
        double low = mode == 0 ? -60 : mode == 1 ? -180 : 0;
        double high = mode == 0 ? 40 : mode == 1 ? 180 : 1;
        foreach (var run in vm.Results.Values)
        {
            var bins = run.Trace.Bins.Where(b => mode==2 || b.Valid).ToArray();
            double Value(ResponseBin b) => mode==0 ? b.Db : mode==1 ? b.Phase : b.Coherence;
            var points = plot.Add.ScatterPoints(bins.Select(b => Math.Log10(b.Hz)).ToArray(),bins.Select(Value).ToArray());
            points.Color = ScottPlot.Color.FromHex(run.Route.Path switch { SpeakerPath.MainLR=>"#46DFCC", SpeakerPath.SubBus1=>"#FFB954", _=>"#BC93FF" });
            points.MarkerSize = 3;
            low = Math.Min(low,bins.Min(Value));
            high = Math.Max(high,bins.Max(Value));
        }
        plot.Axes.SetLimits(Math.Log10(20),Math.Log10(20000),low-.01,high+.01);
        graph.Refresh();
        summary.Text = string.Join("\n",vm.Results.Values.Select(r =>
            $"{r.Route.Path.Vi()} • USB ra {r.Route.Output}{(r.Route.SecondOutput>0?"+"+r.Route.SecondOutput:"")}, tham chiếu ra {r.Route.DryOutput}, vào {r.Route.Reference}, mic {r.Route.Mic} • đỉnh {r.Peak} dBFS • nền {r.Trace.AmbientDbfs:F1} dBFS • {r.Calibration}"));
    }
}
