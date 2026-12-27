using AutoEQ.Application;
using AutoEQ.Audio;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed class AudioMonitor(IAudioCapture capture)
{
    public event Action? Changed;
    public UsbDevice[] Devices { get; private set; } = [];
    public MeterReading? Reading { get; private set; }
    public string Status { get; private set; } = "";
    private CancellationTokenSource? active;
    public bool Running => active != null;

    public void Refresh()
    {
        if (Running) return;
        Devices = [];
        Reading = null;
        try
        {
            Devices = capture.Discover();
            Status = Devices.Length == 0 ? "Không tìm thấy ngõ vào âm thanh USB" : "Chọn XR18 và kiểm tra định tuyến USB.";
        }
        catch (IOException e) { Status = e.Message; }
        Changed?.Invoke();
    }

    public void Stop() => active?.Cancel();

    public async Task Toggle(UsbDevice device, int channel, ISpectrumAnalyzer? analyzer)
    {
        if (Running) { Stop(); return; }
        using var source = new CancellationTokenSource();
        active = source;
        Reading = null;
        Status = "Đang kiểm tra quyền truy cập mic và định dạng USB…";
        Changed?.Invoke();
        try
        {
            var report = new Progress<MeterReading>(r =>
            {
                if (active != source || source.IsCancellationRequested) return;
                Reading = r;
                Status = LevelMeter.Validate(r, channel);
                Changed?.Invoke();
            });
            await capture.MonitorAsync(device, channel, analyzer!, report, source.Token);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { Status = "Đã dừng thu"; }
        catch (IOException e) { Status = e.Message; }
        finally
        {
            active = null;
            Reading = null;
            Changed?.Invoke();
        }
    }
}

internal sealed class AudioPanel : StackPanel
{
    private readonly AudioMonitor vm;
    public void Stop() => vm.Stop();
    public event Action<bool>? Busy;

    public AudioPanel(IAudioCapture capture)
    {
        vm = new(capture);
        Spacing = 10;
        var devices = new ComboBox { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        var scan = new Button { Content = "Quét lại USB" };
        var run = new Button { Content = "Bắt đầu thu" };
        var selector = new ComboBox { ItemsSource = Enumerable.Range(1,18).Select(i => $"USB {i}").ToArray(), SelectedIndex = 15 };
        var routing = new CheckBox { Content = "Tôi đã kiểm tra đường tín hiệu từ XLR 16 đến cổng USB đã chọn trong X AIR Edit" };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Turquoise };
        var levels = new TextBlock();
        var counts = new TextBlock();
        var bars = new WrapPanel();
        var meters = Enumerable.Range(1,18).Select(i =>
        {
            var bar = new ProgressBar { Minimum = -80, Maximum = 0, Value = -80, Width = 125, Height = 7 };
            bars.Children.Add(new StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6, Margin = new Thickness(4),
                Children = { new TextBlock { Text = $"{i:00}", Width = 24 }, bar }
            });
            return bar;
        }).ToArray();
        Children.Add(new Separator());
        Children.Add(new TextBlock { Text = "NGÕ VÀO USB    /    48 kHz    •    MỨC ĐỈNH dBFS", FontSize = 17 });
        Children.Add(devices);
        Children.Add(new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 15,
            Children = { scan, selector, run }
        });
        Children.Add(routing);
        Children.Add(status);
        Children.Add(levels);
        Children.Add(bars);
        Children.Add(counts);
        var analyzer = new AnalyzerPanel();
        Children.Add(analyzer);

        void Render()
        {
            Busy?.Invoke(vm.Running);
            scan.IsEnabled = devices.IsEnabled = selector.IsEnabled = routing.IsEnabled = !vm.Running;
            run.IsEnabled = devices.SelectedItem != null;
            run.Content = vm.Running ? "Dừng thu" : "Bắt đầu thu";
            status.Text = vm.Status;
            int index = selector.SelectedIndex;
            var r = vm.Reading;
            analyzer.Draw(r?.Spectrum, vm.Running);
            string source = routing.IsChecked == true ? "XLR 16" : "Chưa xác nhận";
            levels.Text = r == null ? "RMS  —     Đỉnh  —" :
                $"{source}  /  USB {index+1}      RMS {r.Rms:F1}      Đỉnh {r.Peaks[index]:F1} dBFS";
            counts.Text = r == null ? "" : $"Mẫu chạm ngưỡng {r.Clips}     Mẫu lỗi {r.Invalid}     Khối bị mất {r.Dropped}";
            for (int i=0; i<meters.Length; i++)
            {
                double peak = r?.Peaks[i] ?? -120;
                meters[i].Value = Math.Clamp(peak,-80,0);
                meters[i].Foreground = peak >= -3 ? Brushes.OrangeRed : i == index ? Brushes.Turquoise : Brushes.SteelBlue;
            }
        }
        void Refresh()
        {
            var previous = (devices.SelectedItem as UsbDevice)?.Uid;
            vm.Refresh();
            routing.IsChecked = false;
            devices.ItemsSource = vm.Devices;
            devices.SelectedItem = vm.Devices.FirstOrDefault(d => d.Uid == previous) ??
                                   vm.Devices.FirstOrDefault(CoreAudioCapture.IsXr18);
            Render();
        }
        vm.Changed += Render;
        devices.SelectionChanged += (_, _) => { routing.IsChecked = false; Render(); };
        selector.SelectionChanged += (_, _) => { routing.IsChecked = false; Render(); };
        scan.Click += (_, _) => Refresh();
        run.Click += async (_, _) =>
        {
            if (devices.SelectedItem is UsbDevice device) await vm.Toggle(device, selector.SelectedIndex+1, vm.Running ? null : analyzer.Create());
        };
        Refresh();
    }
}
