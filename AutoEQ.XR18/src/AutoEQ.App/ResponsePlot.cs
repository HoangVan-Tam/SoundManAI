using AutoEQ.XR18;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AutoEQ.App;

internal sealed class ResponsePlot:Control
{
    readonly Pen grid=new(Brush.Parse("#334555")),curve=new(Brushes.Turquoise,2);
    ChannelProcessing? strip;
    int page,band;
    readonly float[] fx=new float[4];
    public Action<int,double>? Edit;
    public Action<int>? SelectBand;
    public ResponsePlot()
    {
        Width=560;Height=180;
        PointerPressed+=(_,e)=>{
            if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)return;
            e.Pointer.Capture(this);
            var point=e.GetPosition(this);
            if(page==0 && strip!=null)
            {
                for(int i=0;i<4;i++)
                {
                    double hz=strip.Band(i).Hz;
                    double dx=point.X-Width*Math.Log10(hz/20)/3;
                    double dy=point.Y-Height*(8-strip.Eq(hz))/32;
                    if(dx*dx+dy*dy>100)continue;
                    SelectBand?.Invoke(i);
                    e.Handled=true;
                    return;
                }
            }
            Drag(point);
            e.Handled=true;
        };
        PointerMoved+=(_,e)=>{if(e.Pointer.Captured==this)Drag(e.GetPosition(this));};
        PointerReleased+=(_,e)=>e.Pointer.Capture(null);
    }
    void Drag(Point point)
    {
        double x=Math.Clamp(point.X/Width,0,1),y=Math.Clamp(1-point.Y/Height,0,1);
        if(page==0)
        {
            double hz=Math.Round(20*Math.Pow(1000,x));
            double gain=strip!.GainAtTarget(band,hz,32*y-24);
            Edit?.Invoke(0,hz);
            Edit?.Invoke(1,gain);
        }
        else if(page==3)Edit?.Invoke(Math.Min(3,(int)(4*x)),BandLevels.Raw(90*y-90));
        else Edit?.Invoke(0,Math.Round(80*x-80));
    }
    public void DrawCurve(int mode,int selected,ChannelProcessing p,Func<int,float> send)
    {
        page=mode;band=selected;strip=p;
        for(int i=0;i<4;i++)fx[i]=send(i);
        InvalidateVisual();
    }
    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brush.Parse("#101D2C"),new Rect(Bounds.Size));
        if(strip is not {} p)return;
        for(int i=1;i<8;i++)
        {
            double x=i*Width/8,y=i*Height/8;
            context.DrawLine(grid,new(x,0),new(x,Height));
            context.DrawLine(grid,new(0,y),new(Width,y));
        }
        if(page==3)
        {
            for(int i=0;i<4;i++)
            {
                double h=Height*Math.Clamp(1+BandLevels.Db(fx[i])/90,0,1);
                context.FillRectangle(Brushes.Turquoise,new Rect((i+.2)*Width/4,Height-h,.6*Width/4,h));
            }
            return;
        }
        double Y(double x)=>Height*(page switch{
            0=>(8-p.Eq(20*Math.Pow(1000,x)))/32,
            1=>(12-p.Compress(80*x-80))/92,
            _=>-p.Gate(80*x-80)/140});
        var previous=new Point(0,Y(0));
        for(int i=1;i<=Width;i++)
        {
            var point=new Point(i,Y(i/Width));
            context.DrawLine(curve,previous,point);
            previous=point;
        }
        if(page==0)
        {
            for(int i=0;i<4;i++)
            {
                double x=Math.Log10(p.Band(i).Hz/20)/3;
                context.DrawEllipse(i==band?Brushes.Gold:Brushes.White,null,new(x*Width,Y(x)),i==band?6:3,i==band?6:3);
            }
        }
        else
        {
            double x=1+(page==1?p.Threshold:p.GateThreshold)/80;
            context.DrawLine(new Pen(Brushes.Gold),new(x*Width,0),new(x*Width,Height));
        }
    }
}
