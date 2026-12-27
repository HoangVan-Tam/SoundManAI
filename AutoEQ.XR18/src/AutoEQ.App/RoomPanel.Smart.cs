using AutoEQ.Audio;
using AutoEQ.Domain;
using AutoEQ.XR18;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Controls.Shapes;

namespace AutoEQ.App;

internal sealed partial class RoomPanel
{
    readonly ComboBox stage=Box(Enumerable.Range(1,8).Select(i=>$"Sân khấu {i:00}").ToArray(),0,155);
    readonly Canvas graph=new(){Width=490,Height=55,Background=Brushes.Black};
    readonly TextBlock risk=Text(""),memoryLine=Text("");
    readonly StackPanel chart=Row();
    readonly ScrollViewer channelList=new();
    StageMemory? memory;
    bool Smart=>direction.SelectedIndex==10 || Checking;

    void InitializeChart()
    {
        var labels=new StackPanel{Spacing=4};
        risk.Foreground=Brushes.Turquoise;
        memoryLine.Foreground=Brushes.LightGray;
        labels.Children.Add(risk);labels.Children.Add(memoryLine);
        chart.Children.Add(graph);chart.Children.Add(labels);
        Children.Add(chart);
        stage.SelectionChanged+=(_,_)=>Reset();
    }
    void Draw(ToneEvidence[] tones,ShieldRoute[] paths,int main,int rta)
    {
        graph.Children.Clear();
        double X(double hz)=>10+460*Math.Log10(hz/120)/2;
        void Place(Control c,double x,double y)
        {
            Canvas.SetLeft(c,x);Canvas.SetTop(c,y);graph.Children.Add(c);
        }
        foreach(int hz in new[]{120,250,500,1000,2000,4000,8000,12000})
        {
            double x=X(hz);
            Place(new Rectangle{Width=1,Height=37,Fill=Brushes.DimGray},x,0);
            Place(new TextBlock{Text=hz>=1000?$"{hz/1000}k":hz.ToString(),FontSize=11},x-8,38);
        }
        var saved=memory?.Read()??[];
        foreach(var e in saved.Take(32))
            Place(new Rectangle{Width=5,Height=3,Fill=Brushes.MediumPurple},X(e.Hz)-2,34);
        foreach(var t in tones.OrderBy(t=>t.Rising))
        {
            double h=Math.Clamp((t.Db+50)*.9,3,33);
            Place(new Rectangle{Width=6,Height=h,Fill=t.Rising?Brushes.OrangeRed:t.Warning?Brushes.Gold:
                t.Musical?Brushes.SkyBlue:Brushes.Turquoise},X(t.Hz)-3,34-h);
        }
        var top=tones.OrderByDescending(t=>t.Rising).ThenByDescending(t=>t.Warning).ThenByDescending(t=>t.Db).FirstOrDefault();
        risk.Foreground=top?.Rising==true?Brushes.OrangeRed:top?.Warning==true?Brushes.Gold:Brushes.Turquoise;
        if(top==null)risk.Text="Tần số (Hz)   •   chờ đỉnh từ −50 dBFS   •   tím là lịch sử";
        else
        {
            string source=top.Usb==main?"Main":top.Usb==rta?"RTA":paths.FirstOrDefault(r=>r.Usb==top.Usb)?.Label??"USB";
            string state=top.Musical?"Có thể là nhạc • giữ EQ":top.Rising?"Nghi hú":top.Warning?"Cảnh báo sớm":"Theo dõi";
            risk.Text=$"{state}   •   {source}   •   {top.Hz:F0} Hz   •   {top.Db:F1} dBFS";
        }
        memoryLine.Text=saved.Count==0?"Chưa có tần số đã cắt tại sân khấu này":
            "Đã gặp   •   "+string.Join("   |   ",saved.OrderByDescending(e=>e.Count).Take(3)
                .Select(e=>$"{(e.Route.Bus>0?"Bus "+e.Route.Bus:"Mic "+e.Route.Mic)} {e.Hz:F0} Hz ×{e.Count}"));
    }
}
