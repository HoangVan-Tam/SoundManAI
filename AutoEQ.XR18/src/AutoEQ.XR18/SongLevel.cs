namespace AutoEQ.XR18;

// 48 kHz K-weighting, three seconds of stereo energy. Estimate only, no gain boosts.
public sealed class SongLevel
{
    sealed class Weight
    {
        double a,b,c,d;
        public double Energy(double x)
        {
            double y=1.53512485958697*x+a;
            a=-2.69169618940638*x+1.69065929318241*y+b;
            b=1.19839281085285*x-.73248077421585*y;
            double z=y+c;
            c=-2*y+1.99004745483398*z+d;
            d=y-.99007225036621*z;
            return z*z;
        }
    }
    readonly Weight left=new(),right=new();
    readonly double[] history=new double[6];
    double energy,target,scale=1;
    int frames,index,count,quiet;
    public double? Loudness {get;private set;}
    public double TrimDb {get;private set;}
    public double Tick(double l,double r)
    {
        energy+=left.Energy(l)+right.Energy(r);
        if(++frames==24000)
        {
            double power=energy/frames;
            frames=0;energy=0;
            if(power<1e-7)
            {
                if(++quiet>=3){count=index=0;target=0;Loudness=null;}
            }
            else
            {
                quiet=0;
                history[index]=power;
                index=(index+1)%history.Length;
                if(count<history.Length)count++;
                if(count==history.Length)
                {
                    Loudness=-.691+10*Math.Log10(history.Sum()/history.Length);
                    target=Math.Clamp(-18-Loudness.Value,-6,0);
                }
            }
        }
        if(TrimDb!=target)
        {
            TrimDb+=Math.Clamp(target-TrimDb,-2d/48000,2d/48000);
            scale=Math.Pow(10,TrimDb/20);
        }
        return scale;
    }
}
