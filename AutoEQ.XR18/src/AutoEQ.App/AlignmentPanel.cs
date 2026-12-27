using System.Globalization;
using AutoEQ.Application;
using AutoEQ.Domain;
using AutoEQ.DSP;
using Avalonia.Controls;
using Avalonia.Media;
using ScottPlot.Avalonia;

namespace AutoEQ.App;

internal sealed class AlignmentPanel : StackPanel
{
    public double Crossover => VietnameseUi.Number(nominal.Text);
    private readonly AvaPlot graph=new() { Height=270 };
    private readonly TextBlock summary=Label("");
    private readonly TextBlock advice=Label("");
    private readonly TextBlock legend=Label("");
    private readonly TextBox nominal=new() { Text="100", Width=85 };
    private readonly ComboBox mode=new() { ItemsSource=new[]{"Tổng hai đường","Pha tương đối"}, SelectedIndex=0 };
    private readonly AlignmentSet set;

    private static TextBlock Label(string text) => new() {Text=text,TextWrapping=TextWrapping.Wrap};

    public AlignmentPanel(AlignmentSet set)
    {
        this.set=set;
        Spacing=12;
        advice.Foreground=Brushes.Turquoise;
        var clear=new Button { Content="Bắt đầu bộ đo mới" };
        Children.Add(Label("Trong Đáp tuyến, đo riêng loa chính và loa siêu trầm, rồi đo cả hai. Giữ nguyên vị trí mic, độ lợi và ngõ tham chiếu. Khi thay đổi hệ thống, hãy bắt đầu bộ đo mới."));
        Children.Add(new StackPanel
        {
            Orientation=Avalonia.Layout.Orientation.Horizontal,Spacing=12,
            Children={Label("Tần số phân tần (Hz)"),nominal,mode,clear}
        });
        Children.Add(summary);
        Children.Add(legend);
        Children.Add(graph);
        Children.Add(advice);
        Children.Add(Label("Độ trễ bao gồm ảnh hưởng của bộ lọc và phòng. Chỉ dựa vào pha âm học thì chưa thể kết luận dây loa có bị đảo cực hay không. Ứng dụng không chỉnh trễ, phân tần hay cực tính."));
        graph.UserInputProcessor.Disable();
        clear.Click+=(_,_)=> { set.Clear(); Refresh(); };
        nominal.TextChanged+=(_,_)=>Refresh();
        mode.SelectionChanged+=(_,_)=>Refresh();
        Refresh();
    }

    public void Refresh()
    {
        var plot=graph.Plot;
        plot.Clear();
        plot.FigureBackground.Color=ScottPlot.Color.FromHex("#202020");
        plot.DataBackground.Color=ScottPlot.Color.FromHex("#101820");
        plot.Axes.Color(ScottPlot.Color.FromHex("#B7C8D4"));
        plot.Grid.MajorLineColor=ScottPlot.Color.FromHex("#2B3945");
        plot.XLabel("Tần số (Hz)");
        bool phase=mode.SelectedIndex==1;
        plot.YLabel(phase?"Loa siêu trầm − loa chính (độ)":"Độ lợi truyền đạt (dB)");
        plot.Axes.SetLimits(40,200,-60,20);
        summary.Text=legend.Text=advice.Text="";
        try
        {
            var traces=set.Get();
            if (!VietnameseUi.TryNumber(nominal.Text,out double hz))
                throw new ArgumentException("Nhập tần số phân tần theo Hz.");
            var result=AlignmentAnalyzer.Analyze(traces.Main,traces.Sub,traces.Combined,hz);
            string crossing=result.CrossingHz is {} f?$"{f:F1} Hz":"chưa xác nhận";
            string interaction=result.InteractionDb is {} gain?$"{gain:+0.0;-0.0;0.0} dB":"chưa có dữ liệu";
            string mismatch=result.SumError is {} err?$"{err:P1}":"chưa có dữ liệu";
            string delay=result.Trusted?$"{result.DelayMs:+0.00;-0.00;0.00} ms (dương = loa siêu trầm đến sau)":"chưa đủ tin cậy";
            summary.Text=$"Phân tần {crossing}   •   Mức cộng so với đường lớn hơn {interaction}\n"+
                $"Độ trễ nhóm tương đối {delay}   •   Sai số tổng phức {mismatch}\n"+
                $"Pha tại {result.CenterHz:F1} Hz  {result.PhaseDegrees:F1}°   •   Độ phân tán {result.PhaseScatter:F1}°\n"+
                $"Đánh giá cực tính   •   {result.Polarity}";
            advice.Text=result.Advice;
            var points=result.Points;
            void Series(string color,Func<Interaction,double?> value,double size)
            {
                var data=points.Where(p=>value(p).HasValue).ToArray();
                if (data.Length==0) return;
                var series=plot.Add.ScatterPoints(data.Select(p=>p.Hz).ToArray(),data.Select(p=>value(p)!.Value).ToArray());
                series.Color=ScottPlot.Color.FromHex(color);
                series.MarkerSize=(float)size;
            }
            if (phase)
            {
                legend.Text="Pha tương đối trong khoảng ±180° • các điểm thuộc vùng chồng lấn đủ tin cậy";
                Series("#46DFCC",p=>p.RelativeDegrees,5);
                plot.Axes.SetLimits(hz/2,hz*2,-190,190);
            }
            else
            {
                legend.Text="Chính • xanh ngọc    Siêu trầm • vàng    Đo chung • tím    Dự đoán • trắng    Đảo cực siêu trầm • đỏ";
                Series("#46DFCC",p=>p.MainDb,4);
                Series("#FFB954",p=>p.SubDb,4);
                Series("#EB7474",p=>p.ReversedDb,3);
                Series("#BC93FF",p=>p.MeasuredDb,7);
                Series("#FFFFFF",p=>p.SumDb,3);
                double top=points.Max(p=>Math.Max(Math.Max(p.MainDb,p.SubDb),
                    Math.Max(p.MeasuredDb??-240,Math.Max(p.SumDb,p.ReversedDb))));
                plot.Axes.SetLimits(hz/2,hz*2,top-50,top+4);
            }
            plot.Add.VerticalLine(result.CenterHz).Color=ScottPlot.Colors.Gray;
        }
        catch (ArgumentException ex) { summary.Text=ex.Message; }
        graph.Refresh();
    }
}
