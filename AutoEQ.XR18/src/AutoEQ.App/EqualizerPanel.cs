using System.Globalization;
using AutoEQ.Domain;
using AutoEQ.DSP;
using Avalonia.Controls;
using Avalonia.Media;
using ScottPlot.Avalonia;

namespace AutoEQ.App;

internal sealed class EqualizerPanel : StackPanel
{
    public Func<EqSettings> ReadSettings { get; }
    private readonly SpeakerPath path;
    private readonly AvaPlot graph = new() { Height = 280 };
    private readonly TextBlock source = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock score = new() { Foreground = Brushes.Turquoise, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock bands = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock findings = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button fit = new() { Content = "Tối ưu và xem trước" };
    private readonly Button cancel = new() { Content = "Hủy", IsEnabled = false };
    private readonly StackPanel options = new() { Spacing = 8 };
    private Run? run, consumed;
    public (Peq[] Filters, EqSettings Settings)? Candidate { get; private set; }
    public event Action? ProposalChanged;
    public void Consume()
    {
        Stop();
        consumed = run ?? consumed;
        run = null;
        Reset();
    }
    private CancellationTokenSource? active;
    public void Stop() => active?.Cancel();

    public EqualizerPanel(SpeakerPath path)
    {
        this.path = path;
        Spacing = 10;
        bool main = path == SpeakerPath.MainLR;
        static StackPanel Row() => new() { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 12 };
        var target = Row();
        var limits = Row();
        TextBox Field(StackPanel row, string label, string value)
        {
            var input = new TextBox { Text = value, Width = 104 };
            row.Children.Add(new StackPanel { Children = { new TextBlock { Text = label },input } });
            input.TextChanged += (_,_) => Reset();
            return input;
        }
        var low = Field(target,"Tần số thấp (Hz)",main ? "100" : "30");
        var high = Field(target,"Tần số cao (Hz)",main ? "12000" : "100");
        var tilt = Field(target,"dB/quãng tám","0");
        var bass = Field(target,"Âm trầm (dB)","0");
        var knee = Field(target,"Điểm gối (Hz)","100");
        var count = Field(limits,"Số dải 1–4","4");
        var cut = Field(limits,"Cắt 0–6 dB","6");
        var boost = Field(limits,"Tăng 0–2 dB","0");
        var minQ = Field(limits,"Q tối thiểu","0,5");
        var maxQ = Field(limits,"Q tối đa","8");
        options.Children.Add(target);
        options.Children.Add(limits);
        var buttons = Row();
        buttons.Children.Add(fit);
        buttons.Children.Add(cancel);
        Children.Add(source);
        Children.Add(options);
        Children.Add(buttons);
        Children.Add(score);
        Children.Add(new TextBlock { Text = "Vàng • đã đo      Trắng • mục tiêu      Xanh ngọc • dự đoán      Đỏ • vùng bảo vệ" });
        Children.Add(graph);
        Children.Add(bands);
        Children.Add(findings);
        cancel.Click += (_,_) => Stop();
        static double Number(TextBox input) => VietnameseUi.Number(input.Text);
        ReadSettings=()=>new EqSettings(path,Number(low),Number(high),
                    new(Number(tilt),Number(bass),Number(knee)),int.TryParse(count.Text,out var bands) ? bands : throw new FormatException("Nhập số dải từ 1 đến 4."),
                    Number(cut),Number(boost),Number(minQ),Number(maxQ));
        fit.Click += async (_,_) =>
        {
            if (run == null || active != null) return;
            var original = run;
            Reset();
            using var sourceToken = new CancellationTokenSource();
            active = sourceToken;
            options.IsEnabled = fit.IsEnabled = false;
            cancel.IsEnabled = true;
            score.Text = "Đang đánh giá các bộ lọc PEQ…";
            try
            {
                var settings = ReadSettings();
                var proposal = await Task.Run(() => PeqOptimizer.Fit(original.Trace,settings,sourceToken.Token));
                if (!sourceToken.IsCancellationRequested && original == run)
                {
                    Display(proposal);
                    Candidate = (proposal.Filters,settings);
                    ProposalChanged?.Invoke();
                }
                else Reset();
            }
            catch (OperationCanceledException) { Reset(); }
            catch (Exception e) when (e is FormatException or OverflowException or ArgumentException)
            { score.Text = e is ArgumentException ? e.Message : "Nhập số thập phân bằng dấu phẩy hoặc dấu chấm. Số dải phải là số nguyên."; }
            finally
            {
                active = null;
                options.IsEnabled = true;
                fit.IsEnabled = run != null;
                cancel.IsEnabled = false;
            }
        };
        graph.UserInputProcessor.Disable();
        Reset();
    }

    public void Update(Run measured)
    {
        if (measured.Route.Path != path || run == measured || consumed == measured) return;
        Stop();
        run = measured;
        Reset();
    }

    private void Reset()
    {
        Candidate = null;
        ProposalChanged?.Invoke();
        source.Text = run == null ? $"Đo {path.Vi()} trong Đáp tuyến để bật tối ưu." :
            $"{path.Vi()}   •   Mic USB {run.Route.Mic}, tham chiếu {run.Route.Reference}   •   {run.Calibration}   •   Chỉ xem trước";
        fit.IsEnabled = run != null && active == null;
        bands.Text = findings.Text = "";
        score.Text = "Chọn dải tần hữu dụng. Đường mục tiêu bám theo mức trung vị đã đo.";
        Draw([]);
    }

    private void Display(Proposal result)
    {
        score.Text = $"Sai số RMS có trọng số   {result.BeforeRms:F2} → {result.AfterRms:F2} dB   •   {result.BoostPolicy}   •   Dự phòng {result.PeakGain:F2} dB";
        bands.Text = result.Filters.Length == 0 ? "Không có bộ lọc nào đạt cả tiêu chí cải thiện và an toàn." :
            string.Join("\n",result.Filters.Select((f,i) => $"{i+1}    PEQ      {f.Hz:F1} Hz      {f.Gain:+0.00;-0.00} dB      Q {f.Q:F2}"));
        findings.Text = result.Features.Length == 0 ? "Không có đỉnh hoặc hõm vượt ngưỡng phát hiện." :
            string.Join("\n",result.Features.GroupBy(f => f.Kind).Select(g =>
                $"{g.Key.Vi()} ({g.Count()})   " + string.Join("   •   ",g.Take(4).Select(f => $"{f.Hz:F1} Hz  {f.Deviation:+0.0;-0.0} dB"))));
        Draw(result.Points);
    }

    private void Draw(Comparison[] points)
    {
        var plot = graph.Plot;
        plot.Clear();
        plot.FigureBackground.Color = ScottPlot.Color.FromHex("#202020");
        plot.DataBackground.Color = ScottPlot.Color.FromHex("#101820");
        plot.Axes.Color(ScottPlot.Color.FromHex("#B7C8D4"));
        plot.Grid.MajorLineColor = ScottPlot.Color.FromHex("#2B3945");
        plot.YLabel("Độ lợi truyền đạt (dB)");
        plot.XLabel("Tần số (Hz)");
        double low = points.Length == 0 ? 20 : points[0].Hz;
        double high = points.Length == 0 ? 20000 : points[^1].Hz;
        double[] ticks = Enumerable.Range(0,7).Select(i => low*Math.Pow(high/low,i/6.0)).ToArray();
        plot.Axes.Bottom.SetTicks(ticks.Select(Math.Log10).ToArray(),ticks.Select(x => $"{x:F0}").ToArray());
        double bottom = -12, top = 12;
        if (points.Length != 0)
        {
            var x = points.Select(p => Math.Log10(p.Hz)).ToArray();
            void Line(Func<Comparison,double> selector,string color)
            {
                var line = plot.Add.ScatterLine(x,points.Select(selector).ToArray());
                line.Color = ScottPlot.Color.FromHex(color);
                line.LineWidth = 2;
            }
            Line(p=>p.Before,"#FFB954");
            Line(p=>p.Target,"#EEF2FF");
            Line(p=>p.Predicted,"#46DFCC");
            var masked = points.Where(p=>p.Protected).ToArray();
            if (masked.Length>0)
                plot.Add.ScatterPoints(masked.Select(p=>Math.Log10(p.Hz)).ToArray(),masked.Select(p=>p.Before).ToArray()).Color = ScottPlot.Colors.Red;
            var values = points.SelectMany(p => new[] { p.Before,p.Target,p.Predicted }).ToArray();
            bottom = values.Min()-3;
            top = values.Max()+3;
        }
        plot.Axes.SetLimits(Math.Log10(low),Math.Log10(high),bottom,top);
        graph.Refresh();
    }
}
