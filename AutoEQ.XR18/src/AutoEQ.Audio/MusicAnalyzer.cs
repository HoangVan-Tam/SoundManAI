using AutoEQ.Application;
using MathNet.Numerics.IntegralTransforms;
using System.Numerics;

namespace AutoEQ.Audio;

public readonly record struct MusicBin(double Hz, double Db, double Phase, double Coherence, bool Valid);
public sealed record MusicTrace(double ReferenceRms, double MicRms, int Windows, MusicBin[] Bins, string Status)
{
    public int Accepted { get; } = Bins.Count(b => b.Valid);
}

// Paired, input-only Welch H1. Keep a finite history so old program material expires.
public sealed class MusicAnalyzer
{
    public const int Size=16384, Hop=Size/2, Rate=48000, MaxWindows=24, Minimum=8;
    private const int End=20000*Size/Rate, First=7;
    private struct Power
    {
        public double X,Y;
        public Complex Cross;
        public int Active;
    }
    private readonly Power[][] history=Enumerable.Range(0,MaxWindows).Select(_=>new Power[End+1]).ToArray();
    private readonly Power[] total=new Power[End+1];
    private readonly double[] hann=Enumerable.Range(0,Size).Select(i=>.5-.5*Math.Cos(2*Math.PI*i/Size)).ToArray();
    private readonly Complex[] x=new Complex[Size], y=new Complex[Size];
    private readonly float[] reference=new float[Size], mic=new float[Size], delay;
    private readonly int refIndex,micIndex;
    private int filled,head,windows,delayIndex;
    private bool clipped;

    public MusicAnalyzer(int referenceChannel,int micChannel,double delayMs=0)
    {
        if(referenceChannel is <1 or >18 || micChannel is <1 or >18 || referenceChannel==micChannel)
            throw new ArgumentException("Chọn hai cổng USB khác nhau từ 1 đến 18.");
        if(!double.IsFinite(delayMs) || delayMs<0 || delayMs>100)
            throw new ArgumentException("Bù trễ tham chiếu phải từ 0 đến 100 ms.");
        refIndex=referenceChannel-1;
        micIndex=micChannel-1;
        delay=new float[(int)Math.Round(delayMs*Rate/1000)];
    }

    public MusicTrace? Add(ReadOnlySpan<float> data)
    {
        if(data.Length%18!=0) throw new ArgumentException("Khung USB không đầy đủ.");
        MusicTrace? result=null;
        for(int i=0;i<data.Length;i+=18)
        {
            float a=data[i+refIndex], b=data[i+micIndex];
            if(!float.IsFinite(a) || !float.IsFinite(b)) throw new IOException("Mẫu USB lỗi. Hãy dừng và kiểm tra đường thu.");
            if(delay.Length>0)
            {
                (a,delay[delayIndex])=(delay[delayIndex],a);
                delayIndex=(delayIndex+1)%delay.Length;
            }
            reference[filled]=a;
            mic[filled++]=b;
            clipped|=Math.Abs(a)>=1 || Math.Abs(b)>=1;
            if(filled<Size) continue;
            result=Analyze();
            if(windows==0) filled=0;
            else
            {
                Array.Copy(reference,Hop,reference,0,Hop);
                Array.Copy(mic,Hop,mic,0,Hop);
                filled=Hop;
            }
            clipped=false;
        }
        return result;
    }

    private MusicTrace Analyze()
    {
        double a=0,b=0;
        for(int i=0;i<Size;i++)
        {
            a+=reference[i]*reference[i];
            b+=mic[i]*mic[i];
            x[i]=reference[i]*hann[i];
            y[i]=mic[i]*hann[i];
        }
        double refDb=Db(a/Size),micDb=Db(b/Size);
        if(clipped || refDb < -75 || micDb < -80)
        {
            Array.Clear(total);
            head=windows=0;
            return new(refDb,micDb,0,[],clipped?"Quá tải • kiểm tra độ lợi hai ngõ vào":
                refDb < -75?"Thiếu nhạc tham chiếu • kiểm tra đường gửi USB":"Mic quá nhỏ • kiểm tra cổng và độ lợi");
        }

        Fourier.Forward(x,FourierOptions.NoScaling);
        Fourier.Forward(y,FourierOptions.NoScaling);
        var row=history[head];
        double strongest=0;
        for(int i=First;i<=End;i++)
        {
            ref var t=ref total[i];
            ref var old=ref row[i];
            if(windows==MaxWindows)
            {
                t.X-=old.X; t.Y-=old.Y; t.Cross-=old.Cross; t.Active-=old.Active;
            }
            old.X=Square(x[i]);
            old.Y=Square(y[i]);
            old.Cross=y[i]*Complex.Conjugate(x[i]);
            old.Active=old.X>Size*Size/16d*1e-10 ? 1 : 0;
            t.X+=old.X; t.Y+=old.Y; t.Cross+=old.Cross; t.Active+=old.Active;
            strongest=Math.Max(strongest,t.X);
        }
        head=(head+1)%MaxWindows;
        windows=Math.Min(windows+1,MaxWindows);
        if(windows<Minimum) return new(refDb,micDb,windows,[],$"Đang tích lũy phổ • {windows}/{Minimum} cửa sổ");
        double threshold=Math.Max(strongest*1e-5,windows*Size*Size/16d*1e-10);
        var bins=new List<MusicBin>(End);
        int accepted=0;
        for(int i=First;i<=End;i++)
        {
            var t=total[i];
            if(t.X<threshold || t.Active<4 || t.Y<=0) continue;
            double c=Math.Clamp(Square(t.Cross)/(t.X*t.Y),0,1);
            bool valid=c>=.8;
            if(valid) accepted++;
            bins.Add(new(i*(double)Rate/Size,Db(Square(t.Cross/t.X)),t.Cross.Phase*180/Math.PI,c,valid));
        }
        string status=accepted==0?"Chưa có điểm tin cậy • kiểm tra tham chiếu và trễ":
            $"Đủ tin cậy {accepted}/{bins.Count} ô có tham chiếu • {windows} cửa sổ";
        return new(refDb,micDb,windows,bins.ToArray(),status);
    }

    private static double Square(Complex z)=>z.Real*z.Real+z.Imaginary*z.Imaginary;
    private static double Db(double power)=>10*Math.Log10(Math.Max(1e-14,power));
}

// Test input only. The source color changes first, then the simulated path gain changes.
public sealed class MusicDemo
{
    private readonly Random random=new(1018);
    private readonly float[] samples=new float[18*2400], delayed=new float[240];
    private int pos;
    private float previous;
    public double Seconds=>pos/48000d;
    public MusicTrace? Next(MusicAnalyzer analyzer)
    {
        for(int i=0;i<samples.Length;i+=18,pos++)
        {
            double t=Seconds%30;
            float noise=(float)(random.NextDouble()-.5)*.25f;
            float source=t<10?noise:(noise+.85f*previous)*.6f;
            previous=noise;
            samples[i+14]=source;
            samples[i+15]=delayed[pos%240]*(t<20?.5f:.25f);
            delayed[pos%240]=source;
        }
        return analyzer.Add(samples);
    }
}
