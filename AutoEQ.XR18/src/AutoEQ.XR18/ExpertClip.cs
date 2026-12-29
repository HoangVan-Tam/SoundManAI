namespace AutoEQ.XR18;

public sealed record ExpertClip(float[] Mono,double Level,double Peak,double? Balance)
{
    public static ExpertClip Read(string[] paths,long position,int ch,CancellationToken ct)
    {
        using var recording=new SoundcheckRecording(paths);
        const int frames=4*SoundcheckRecording.Rate;
        if(ch is <1 or >16 || recording.Channels<2 || recording.Channels<ch || recording.Frames<frames)
            throw new IOException("Cần WAV đa kênh có kênh đã chọn và dài ít nhất 4 giây.");
        recording.Seek(Math.Clamp(position,0,recording.Frames-frames));
        var block=new float[SoundcheckRecording.Block*recording.Channels];
        var mono=new float[frames];
        double energy=0,peak=0,others=0;
        for(int i=0;i<mono.Length;)
        {
            ct.ThrowIfCancellationRequested();
            int count=recording.Read(block);
            if(count==0)throw new EndOfStreamException();
            for(int j=0;j<count && i<mono.Length;j++)
            {
                double v=mono[i++]=block[j*recording.Channels+ch-1];
                for(int k=0;k<Math.Min(16,recording.Channels);k++)
                {
                    if(k==ch-1)continue;
                    double other=block[j*recording.Channels+k];
                    others+=other*other;
                }
                energy+=v*v;peak=Math.Max(peak,Math.Abs(v));
            }
        }
        double level=10*Math.Log10(Math.Max(1e-12,energy/frames));
        double? balance=others>1e-8?level-10*Math.Log10(others/frames):null;
        return new(mono,level,20*Math.Log10(Math.Max(1e-6,peak)),balance);
    }
}
