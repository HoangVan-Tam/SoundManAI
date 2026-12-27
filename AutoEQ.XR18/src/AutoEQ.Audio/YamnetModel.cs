using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using AutoEQ.Domain;
namespace AutoEQ.Audio;

public sealed record InstrumentVote(Instrument Kind,double Score);
public sealed class YamnetModel:IDisposable
{
    private readonly InferenceSession session;
    private static readonly (Instrument kind,int[] labels)[] Groups=[
        (Instrument.Lead,[24,25,29,30,31,32]),(Instrument.Speech,[0]),(Instrument.Kick,[163]),
        (Instrument.Snare,[160,161]),(Instrument.Bass,[137,189]),(Instrument.Keys,[147,148,149,150,151,152,153,155]),
        (Instrument.Acoustic,[138,141]),(Instrument.Electric,[136]),(Instrument.Cymbals,[166,167]),
        (Instrument.Brass,[180,181,182,183,192])];
    public YamnetModel()
    {
        string path=Path.Combine(AppContext.BaseDirectory,"Yamnet","yamnet.onnx");
        using var file=File.OpenRead(path);
        if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file))!="844EE869CA5426D12C6AA1876280C40099487BDA74827DA1CCBEEAFFBE7143DD")
            throw new IOException("Mô hình YAMNet không khớp bản đã kiểm tra.");
        using var options=new SessionOptions{IntraOpNumThreads=2,InterOpNumThreads=1};
        session=new InferenceSession(path,options);
    }
    public static InstrumentVote Decode(float[] scores)
    {
        if(scores.Length==0 || scores.Length%521!=0 || scores.Any(v=>!float.IsFinite(v)))throw new IOException("Kết quả AI không hợp lệ.");
        var ranked=Groups.Select(g=>new InstrumentVote(g.kind,Enumerable.Range(0,scores.Length/521)
            .Average(f=>g.labels.Max(i=>scores[f*521+i])))).OrderByDescending(x=>x.Score).ToArray();
        return ranked[0].Score<.20 || ranked[0].Score-ranked[1].Score<.07?
            new(Instrument.Unknown,ranked[0].Score):ranked[0];
    }
    // Low-pass before decimation by three. Work with mono, full scale -1..1.
    public static float[] Downsample(float[] input)
    {
        var taps=new double[63];
        for(int i=0;i<taps.Length;i++)
        {
            int k=i-31;
            taps[i]=(k==0?.30:Math.Sin(.30*Math.PI*k)/(Math.PI*k))*(.54+.46*Math.Cos(Math.PI*k/31));
        }
        double scale=taps.Sum();
        var result=new float[input.Length/3];
        for(int i=0;i<result.Length;i++)
        {
            double value=0;
            for(int j=0;j<taps.Length;j++)
            {
                int n=i*3+j-31;
                if((uint)n<input.Length)value+=input[n]*taps[j];
            }
            result[i]=(float)Math.Clamp(value/scale,-1,1);
        }
        return result;
    }
    public InstrumentVote Predict(float[] input)
    {
        if(input.Length<48000 || input.Any(x=>!float.IsFinite(x)))throw new IOException("Cần ít nhất 1 giây tín hiệu 48 kHz hợp lệ.");
        var pcm=Downsample(input);
        var value=NamedOnnxValue.CreateFromTensor(session.InputMetadata.Keys.Single(),new DenseTensor<float>(pcm,[pcm.Length]));
        using var result=session.Run([value]);
        return Decode(result.Single(t=>t.AsTensor<float>().Dimensions[^1]==521).AsTensor<float>().ToArray());
    }
    public void Dispose()=>session.Dispose();
}
