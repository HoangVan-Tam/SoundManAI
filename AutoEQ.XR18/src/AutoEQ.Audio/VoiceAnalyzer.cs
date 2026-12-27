using AutoEQ.Domain;
using MathNet.Numerics.IntegralTransforms;
using System.Numerics;

namespace AutoEQ.Audio;
public static class VoiceAnalyzer
{
    // Dry mono, 48 kHz. Count separated events, not overlapping windows.
    public static VoiceSample Measure(float[] mono,CancellationToken token=default)
    {
        if(mono.Length!=RoomFusion.Frames || mono.Any(v=>!float.IsFinite(v)))throw new IOException("Cần 4 giây giọng sạch ở 48 kHz.");
        const int size=2048;
        var fft=new Complex[size];
        var pitches=new List<double>();var body=new List<double>();var clarity=new List<double>();
        int s=0,p=0,lastS=-10,lastP=-10;
        double previousLow=-120;
        double Db(double power)=>10*Math.Log10(Math.Max(1e-12,power));
        double Median(List<double> v)=>v.Order().ElementAt(v.Count/2);
        for(int pos=0,frame=0;pos+size<=mono.Length;pos+=960,frame++)
        {
            token.ThrowIfCancellationRequested();
            for(int j=0;j<size;j++)fft[j]=mono[pos+j]*(.5-.5*Math.Cos(Math.Tau*j/size));
            Fourier.Forward(fft,FourierOptions.NoScaling);
            double Band(int a,int b)
            {
                double sum=0;
                for(int k=(int)Math.Ceiling(a*size/48000d);k*48000d/size<b;k++)
                    sum+=fft[k].Real*fft[k].Real+fft[k].Imaginary*fft[k].Imaginary;
                return Db(sum*2/(size*size*.375));
            }
            double low=Band(45,145),warm=Band(145,450),mid=Band(450,1800),high=Band(1800,4800),air=Band(4800,10000);
            if(air> -45 && air>mid+4 && air>high && frame-lastS>=6)s++;
            if(air> -45 && air>mid+4 && air>high)lastS=frame;
            if(low> -36 && low>previousLow+9 && low>mid+10 && frame-lastP>=7){p++;lastP=frame;}
            previousLow=low;
            if(mid< -55 && warm< -55 && low< -55)continue;
            if(frame%3!=0)continue;
            // Average groups of six samples before normalized autocorrelation at 8 kHz.
            var x=new double[340];double mean=0;
            for(int j=0;j<x.Length;j++)
            {
                for(int k=0;k<6;k++)x[j]+=mono[pos+j*6+k]/6d;
                mean+=x[j];
            }
            for(int j=0;j<x.Length;j++)x[j]-=mean/x.Length;
            double best=.62;int lag=0;
            for(int l=14;l<=110;l++)
            {
                double a=0,b=0,c=0;
                for(int j=l;j<x.Length;j++){a+=x[j]*x[j-l];b+=x[j]*x[j];c+=x[j-l]*x[j-l];}
                double score=a/Math.Sqrt(b*c+1e-20);
                if(score>best+.018){best=score;lag=l;}
            }
            if(lag==0)continue;
            pitches.Add(8000d/lag);
            body.Add(warm-mid);clarity.Add(high-mid);
        }
        var stats=Dynamics.Measure(mono);
        return pitches.Count<5?new(0,0,0,s,p,stats.Crest-stats.Loud):
            new(Median(pitches),Median(body),Median(clarity),s,p,stats.Crest-stats.Loud);
    }
}
