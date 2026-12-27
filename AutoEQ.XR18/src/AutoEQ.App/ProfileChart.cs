using AutoEQ.Calibration;
using AutoEQ.Domain;
using ScottPlot.Avalonia;

namespace AutoEQ.App;

internal sealed class ProfileChart : AvaPlot
{
    public ProfileChart()
    {
        Height=245;
        UserInputProcessor.Disable();
        Plot.FigureBackground.Color=ScottPlot.Color.FromHex("#202020");
        Plot.DataBackground.Color=ScottPlot.Color.FromHex("#101820");
        Plot.Axes.Color(ScottPlot.Color.FromHex("#B7C8D4"));
        Plot.Grid.MajorLineColor=ScottPlot.Color.FromHex("#2B3945");
        double[] ticks=[20,50,100,200,500,1000,2000,5000,10000,20000];
        Plot.Axes.Bottom.SetTicks(ticks.Select(Math.Log10).ToArray(),["20","50","100","200","500","1k","2k","5k","10k","20k"]);
        Plot.XLabel("Tần số (Hz)");
        Plot.YLabel("Độ lợi đo được (dB)");
    }

    public void ShowTraces(Profile? p,Profile? other,int index)
    {
        Plot.Clear();
        var bounds=new List<double>();
        void Add(Response? trace,string color)
        {
            if (trace==null) return;
            var data=trace.Bins.Where(b=>b.Valid && double.IsFinite(b.Db)).ToArray();
            if (data.Length==0) return;
            bounds.AddRange(data.Select(b=>b.Db));
            var pts=Plot.Add.ScatterPoints(data.Select(b=>Math.Log10(b.Hz)).ToArray(),data.Select(b=>b.Db).ToArray());
            pts.Color=ScottPlot.Color.FromHex(color);
            pts.MarkerSize=3;
        }
        if (index>=0)
        {
            Add(p?.Before.ElementAtOrDefault(index)?.Trace,"#FFB954");
            Add(p?.After.ElementAtOrDefault(index)?.Trace,"#46DFCC");
            Add(other?.After.ElementAtOrDefault(index)?.Trace,"#BC93FF");
        }
        Plot.Axes.SetLimits(Math.Log10(20),Math.Log10(20000),bounds.Count==0?-60:bounds.Min()-3,bounds.Count==0?15:bounds.Max()+3);
        Refresh();
    }
}
