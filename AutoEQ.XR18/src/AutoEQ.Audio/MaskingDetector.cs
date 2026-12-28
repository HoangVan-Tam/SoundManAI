using System.Numerics;

namespace AutoEQ.Audio;

public sealed record MaskingRisk(int Louder,int Quieter,int LowHz,int HighHz,double DifferenceDb);

// Synchronous 48 kHz inputs only. One Hann spectrum per channel per quarter second.
internal sealed class MaskingDetector
{
    const int N=4096, Period=12000;
    static readonly int[] edges=[40,125,250,500,1000,2000,4000,8000,16000];
    static readonly double[] window=Enumerable.Range(0,N).Select(i=>.5-.5*Math.Cos(2*Math.PI*i/N)).ToArray();
    readonly float[][] samples=Enumerable.Range(0,16).Select(_=>new float[N]).ToArray();
    readonly Complex[] fft=new Complex[N];
    readonly double[,] bands=new double[16,edges.Length-1];
    readonly int[,,] streak=new int[16,16,edges.Length-1];
    int position,mask;
    public MaskingRisk? Risk {get;private set;}

    public void Reset()
    {
        position=0;
        Risk=null;
        Array.Clear(streak);
    }

    public void Add(ReadOnlySpan<float> data,int channels,int[]? sources)
    {
        int next=(1<<Math.Min(channels,16))-1;
        if(sources!=null)
        {
            next=0;
            foreach(int channel in sources)next|=1<<(channel-1);
        }
        if(next!=mask){Reset();mask=next;}
        if(BitOperations.PopCount((uint)mask)<2)return;
        while(!data.IsEmpty)
        {
            int count=Math.Min(Period-position,data.Length/channels);
            int start=Math.Max(0,Period-N-position);
            if(start<count)
                for(int i=0;i<16;i++)
                    if((mask & (1<<i))!=0)
                        for(int j=start;j<count;j++)
                            samples[i][position+j-(Period-N)]=data[j*channels+i];
            position+=count;
            data=data[(count*channels)..];
            if(position==Period){position=0;Analyze();}
        }
    }

    // Fixed-size radix-2 FFT. No thread-pool work or allocations on the capture path.
    static readonly Complex[] roots=Enumerable.Range(0,N/2)
        .Select(i=>Complex.FromPolarCoordinates(1,-2*Math.PI*i/N)).ToArray();
    static readonly int[] permutation=Enumerable.Range(0,N).Select(x=>{
        int reversed=0;
        for(int bit=1;bit<N;bit<<=1){reversed=(reversed<<1)|(x&1);x>>=1;}
        return reversed;
    }).ToArray();

    void Transform(float[] input)
    {
        for(int j=0;j<N;j++)fft[permutation[j]]=input[j]*window[j];
        for(int half=1;half<N;half*=2)
        {
            int step=N/(2*half);
            for(int offset=0;offset<N;offset+=half*2)
                for(int j=0;j<half;j++)
                {
                    int a=offset+j;
                    var even=fft[a];
                    var odd=fft[a+half]*roots[j*step];
                    fft[a]=even+odd;
                    fft[a+half]=even-odd;
                }
        }
    }

    void Analyze()
    {
        Array.Clear(bands);
        for(int i=0;i<16;i++)
        {
            if((mask & (1<<i))==0)continue;
            Transform(samples[i]);
            double total=0;
            for(int k=1,b=0;k<N/2;k++)
            {
                var x=fft[k];
                double power=(x.Real*x.Real+x.Imaginary*x.Imaginary)*16/(3d*N*N);
                total+=power;
                double hz=k*48000d/N;
                if(hz<edges[0] || hz>=edges[^1])continue;
                while(hz>=edges[b+1])b++;
                bands[i,b]+=power;
            }
            // Suppress weak leakage and bands below -50 dBFS RMS.
            for(int b=0;b<edges.Length-1;b++)
                if(!double.IsFinite(total) || bands[i,b]<Math.Max(1e-5,total*.12))bands[i,b]=0;
        }
        Risk=null;
        double best=0;
        for(int a=0;a<16;a++)
        for(int c=a+1;c<16;c++)
        for(int b=0;b<edges.Length-1;b++)
        {
            double x=bands[a,b],y=bands[c,b];
            int hi=x>y?a:c,lo=x>y?c:a;
            streak[lo,hi,b]=0;
            double weak=Math.Min(x,y),strong=Math.Max(x,y);
            // Require a persistent 3–18 dB imbalance in the same direction.
            if(weak==0 || strong<weak*1.995 || strong>weak*63.096)
            {
                streak[hi,lo,b]=0;
                continue;
            }
            streak[hi,lo,b]=Math.Min(3,streak[hi,lo,b]+1);
            if(streak[hi,lo,b]<3 || weak<=best)continue;
            best=weak;
            Risk=new(hi+1,lo+1,edges[b],edges[b+1],10*Math.Log10(strong/weak));
        }
    }
}
