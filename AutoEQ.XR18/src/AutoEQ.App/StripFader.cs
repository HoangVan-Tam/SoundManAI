using System.Globalization;
using AutoEQ.XR18;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AutoEQ.App;

// Fader position follows the console taper. Meter segments use a separate dBFS scale.
internal sealed class StripFader : Control
{
    static readonly IBrush slot=Brush.Parse("#080E15"),off=Brush.Parse("#303F50"),green=Brush.Parse("#48DDA1"),
        yellow=Brush.Parse("#F6C461"),red=Brush.Parse("#FF727B"),muted=Brush.Parse("#98ABBF"),
        metal=Brush.Parse("#A4B5C9"),edge=Brush.Parse("#536982"),ink=Brush.Parse("#233448");
    static readonly int[] marks=[10,0,-10,-20,-30,-45,-60];
    readonly FormattedText[] labels=marks.Select(n=>new FormattedText(n>0?"+10":n.ToString(),
        CultureInfo.InvariantCulture,FlowDirection.LeftToRight,Typeface.Default,10,n==0?Brushes.White:muted)).ToArray();
    readonly Action<double> move;
    float? level;
    int lit;
    bool writable,drag;
    double offset;
    double Span=>Math.Max(1,Bounds.Height-34);
    double Y(double raw)=>17+Span*(1-raw);
    public StripFader(int channel,Action<double> move)
    {
        this.move=move;Height=215;Width=80;
        AutomationProperties.SetName(this,$"Fader kênh {channel}");
    }
    public void SetLevel(float? value,bool canEdit)
    {
        Focusable=writable=canEdit && value.HasValue;
        if(!writable)drag=false;
        if(level==value)return;
        level=value;InvalidateVisual();
    }
    public void Meter(double db)
    {
        int count=double.IsFinite(db)?(int)Math.Clamp(Math.Ceiling((db+60)*.6),0,36):0;
        if(count!=lit){lit=count;InvalidateVisual();}
    }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var p=e.GetCurrentPoint(this);
        if(!writable || !p.Properties.IsLeftButtonPressed || Math.Abs(p.Position.X-43)>19 || level==null)return;
        if(Math.Abs(p.Position.Y-Y(level.Value))>18)return;
        offset=p.Position.Y-Y(level.Value);drag=true;Focus();e.Pointer.Capture(this);
        e.Handled=true;
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if(!drag || !writable)return;
        move(Math.Clamp(1-(e.GetPosition(this).Y-offset-17)/Span,0,.75));
        e.Handled=true;
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if(!drag)return;
        drag=false;e.Pointer.Capture(null);e.Handled=true;
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e){drag=false;base.OnPointerCaptureLost(e);}
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if(!writable || level is not float v || e.Key is not (Key.Up or Key.Down))return;
        var db=Math.Max(-89,BandLevels.Db(v))+(e.Key==Key.Up?.5:-.5);
        move(BandLevels.Raw(Math.Min(0,db)));e.Handled=true;
    }
    public override void Render(DrawingContext dc)
    {
        void Box(IBrush brush,double x,double y,double w,double h,double r=0)=>dc.DrawRectangle(brush,null,new Rect(x,y,w,h),r,r);
        Box(Brushes.Transparent,0,0,84,Bounds.Height);
        Box(off,38,11,10,Span+12,5);Box(slot,39,12,8,Span+10,4);
        for(int i=0;i<marks.Length;i++)
        {
            double y=Y(BandLevels.Raw(marks[i]));
            dc.DrawText(labels[i],new Point(21-labels[i].Width,y-labels[i].Height/2));
            Box(i==1?green:edge,25,y,9,1);Box(i==1?green:edge,52,y,9,1);
        }
        for(int j=0;j<36;j++)
        {
            double step=(Span+6)/36;
            Box(j>=lit?off:j>=34?red:j>=28?yellow:green,69,14+(35-j)*step,9,step-1.5,1);
        }
        if(level is not float f)return;
        var top=Y(f)-14;
        Box(slot,27,top+2,32,30,4);Box(edge,28,top,30,28,3);
        Box(metal,28,top,30,24,3);Box(Brushes.White,30,top,26,1);
        Box(ink,28,top+11,30,4);Box(green,29,top+12,28,2);
        foreach(int line in new[]{4,7,18,21})Box(edge,34,top+line,18,1);
    }
}
