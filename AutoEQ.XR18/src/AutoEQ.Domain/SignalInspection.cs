namespace AutoEQ.Domain;

public enum SignalFault { Clear,Hum50,Hum60,Clipping,Noise,Lost }
public readonly record struct MicOffset(int Delay,bool Inverted)
{
    // A positive lag means the second microphone arrived later.
    public static MicOffset? Find(ReadOnlySpan<float> a,ReadOnlySpan<float> b)
    {
        if(a.Length<1024 || b.Length<1024)return null;
        const int range=96;
        Span<double> scores=stackalloc double[range*2+1];
        double best=0;
        int lag=0;
        for(int d=-range;d<=range;d++)
        {
            double xx=0,yy=0,xy=0;
            for(int i=range+1;i<1024-range;i+=2)
            {
                double x=a[i]-a[i-1],y=b[i+d]-b[i+d-1];
                xx+=x*x;yy+=y*y;xy+=x*y;
            }
            double r=xx>.0001 && yy>.0001?xy/Math.Sqrt(xx*yy):0;
            scores[d+range]=r;
            if(Math.Abs(r)>Math.Abs(best)){best=r;lag=d;}
        }
        if(Math.Abs(best)<.88 || lag==0 && best>0)return null;
        for(int d=-range;d<=range;d++)
            if(Math.Abs(d-lag)>2 && Math.Abs(scores[d+range])>Math.Abs(best)-.08)return null;
        return new(lag,best<0);
    }
}

public static class SignalInspection
{
    public static string Describe(SignalFault f)=>f switch{
        SignalFault.Hum50=>"Ù 50 Hz",SignalFault.Hum60=>"Ù 60 Hz",
        SignalFault.Noise=>"Nhiễu cao tần",SignalFault.Clipping=>"Rè / chạm đỉnh",
        SignalFault.Lost=>"Mất tín hiệu hoặc tắt nguồn",_=>""};

    public static SignalFault Inspect(ReadOnlySpan<float> data,bool wasActive)
    {
        if(data.Length<4800)return SignalFault.Clear;
        double energy=0,diff=0;
        int clipped=0;
        double previous=0;
        foreach(float x in data)
        {
            if(!float.IsFinite(x))throw new IOException("Mẫu âm thanh không hợp lệ.");
            if(Math.Abs(x)>=.999)clipped++;
            energy+=x*x;
            diff+=(x-previous)*(x-previous);
            previous=x;
        }
        if(clipped>=3)return SignalFault.Clipping;
        if(energy<data.Length*1e-10)return wasActive?SignalFault.Lost:SignalFault.Clear;
        if(energy<data.Length*1e-6)return SignalFault.Clear;
        if(diff>1.65*energy && energy<data.Length*.001)return SignalFault.Noise;
        if(Tone(data,50)>energy*.68)return SignalFault.Hum50;
        if(Tone(data,60)>energy*.68)return SignalFault.Hum60;
        return SignalFault.Clear;
    }

    static double Tone(ReadOnlySpan<float> data,int hz)
    {
        double k=2*Math.Cos(2*Math.PI*hz/48000),a=0,b=0;
        foreach(float x in data){double v=x+k*a-b;b=a;a=v;}
        return 2*(a*a+b*b-k*a*b)/data.Length;
    }
}
