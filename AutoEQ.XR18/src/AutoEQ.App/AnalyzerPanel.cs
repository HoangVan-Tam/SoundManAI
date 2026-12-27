using AutoEQ.Application;
using AutoEQ.Audio;
using Avalonia.Controls;
using Avalonia.Media;
using ScottPlot.Avalonia;

namespace AutoEQ.App;

internal sealed class AnalyzerPanel : StackPanel
{
    private readonly AvaPlot graph = new() { Height = 265 };
    private readonly TextBlock peaks = new() { Foreground = Brushes.Turquoise, TextWrapping = TextWrapping.Wrap };
    private static readonly int[] Sizes = [1024, 2048, 4096, 8192, 16384, 32768];
    private static readonly double[] Times = [0, .1, .5, 1, 2];
    private static readonly int[] Fractions = [0, 12, 3];
    private readonly ComboBox size = new() { ItemsSource = Sizes, SelectedIndex = 3 };
    private readonly ComboBox average = new() { ItemsSource = new[] {"Tắt", "100 ms", "500 ms", "1 s", "2 s"}, SelectedIndex = 2 };
    private readonly ComboBox smoothing = new() { ItemsSource = new[] {"Tắt", "1/12 quãng tám", "1/3 quãng tám"}, SelectedIndex = 1 };
    private Spectrum? shown;
    private readonly StackPanel options = new() { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 20 };

    public ISpectrumAnalyzer Create() => new SpectrumAnalyzer(Sizes[size.SelectedIndex],
        Times[average.SelectedIndex], Fractions[smoothing.SelectedIndex]);

    public AnalyzerPanel(bool live = false)
    {
        Spacing = 8;
        void Option(string title, ComboBox control) => options.Children.Add(new StackPanel
        {
            Spacing = 4, Children = { new TextBlock { Text = title }, control }
        });
        Option("Kích thước FFT", size);
        Option("Lấy trung bình", average);
        Option("Làm mượt", smoothing);
        Children.Add(new TextBlock { Text = "PHỔ TRỰC TIẾP    /    HANN    •    CHỒNG LẤP 50%", FontSize = 17 });
        if (!live) Children.Add(options); else graph.Height = 215;
        Children.Add(graph);
        Children.Add(peaks);
        var plot = graph.Plot;
        plot.FigureBackground.Color = ScottPlot.Color.FromHex("#202020");
        plot.DataBackground.Color = ScottPlot.Color.FromHex("#101820");
        plot.Axes.Color(ScottPlot.Color.FromHex("#B7C8D4"));
        plot.Grid.MajorLineColor = ScottPlot.Color.FromHex("#2B3945");
        plot.YLabel("dBFS / ô tần số");
        plot.XLabel("Tần số (Hz)");
        double[] ticks = [20, 50, 100, 200, 500, 1000, 2000, 5000, 10000, 20000];
        plot.Axes.Bottom.SetTicks(ticks.Select(Math.Log10).ToArray(),
            ["20","50","100","200","500","1k","2k","5k","10k","20k"]);
        graph.UserInputProcessor.Disable();
        Draw(null, false);
    }

    public void Draw(Spectrum? frame, bool running)
    {
        options.IsEnabled = !running;
        if (frame != null && frame == shown) return;
        shown = frame;
        var plot = graph.Plot;
        plot.Clear();
        if (frame == null)
            peaks.Text = running ? "Đang chờ đủ mẫu cho một cửa sổ FFT…" : "Bắt đầu thu để phân tích ngõ vào USB đã chọn.";
        else
        {
            int first = (int)Math.Ceiling(20 / frame.BinHz);
            int end = (int)Math.Floor(20000 / frame.BinHz) + 1;
            var x = new double[end-first];
            for (int i = first; i < end; i++) x[i-first] = Math.Log10(i * frame.BinHz);
            var line = plot.Add.ScatterLine(x, frame.Db[first..end]);
            line.Color = ScottPlot.Color.FromHex("#46DFCC");
            line.LineWidth = 1.5f;
            peaks.Text = $"Đỉnh trước làm mượt   •   {frame.BinHz:F2} Hz/ô   " +
                string.Join("   |   ", frame.Peaks.Select(p => $"{p.Hz:F1} Hz  {p.Db:F1} dBFS"));
            if (frame.Peaks.Length == 0) peaks.Text += "Không có đỉnh vượt −100 dBFS";
        }
        plot.Axes.SetLimits(Math.Log10(20), Math.Log10(20000), -120, 6);
        graph.Refresh();
    }
}
