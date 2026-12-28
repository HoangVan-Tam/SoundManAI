using NAudio.Wave;
using NAudio.Dmo;
using System.Buffers.Binary;
using System.Globalization;

namespace AutoEQ.XR18;

// One frame clock for all files. Stems start at frame zero and shorter ones end in silence.
public sealed class SoundcheckRecording:IDisposable
{
    public const int Rate=48000,Block=512;
    sealed record Track(WaveFileReader Reader,int Offset,int Bytes,bool Floating,byte[] Buffer);
    readonly List<Track> tracks=[];
    readonly List<string> labels=[];
    public IReadOnlyList<string> Labels=>labels;
    public int Channels=>labels.Count;
    public long Frames {get;private set;}
    public long Position {get;private set;}

    public SoundcheckRecording(IEnumerable<string> paths)
    {
        try
        {
            var order=StringComparer.Create(CultureInfo.InvariantCulture,CompareOptions.NumericOrdering|CompareOptions.IgnoreCase);
            foreach(var path in paths.OrderBy(p=>Path.GetFileName(p),order))
            {
                var reader=new WaveFileReader(path);
                try
                {
                    var f=reader.WaveFormat;
                    var encoding=f.Encoding;
                    if(encoding==WaveFormatEncoding.Extensible)
                    {
                        // WAVEFORMATEXTENSIBLE stores the subtype after valid bits and channel mask.
                        var subtype=f switch{
                            WaveFormatExtensible ext=>ext.SubFormat,
                            WaveFormatExtraData extra when extra.ExtraSize>=22=>new Guid(extra.ExtraData.AsSpan(6,16)),
                            _=>Guid.Empty};
                        if(subtype==AudioMediaSubtypes.MEDIASUBTYPE_PCM)encoding=WaveFormatEncoding.Pcm;
                        if(subtype==AudioMediaSubtypes.MEDIASUBTYPE_IEEE_FLOAT)encoding=WaveFormatEncoding.IeeeFloat;
                    }
                    int size=f.BitsPerSample/8;
                    bool floating=encoding==WaveFormatEncoding.IeeeFloat;
                    if(f.SampleRate!=Rate || f.Channels<1 || Channels+f.Channels>18 ||
                       f.BlockAlign!=size*f.Channels || reader.Length==0 || reader.Length%f.BlockAlign!=0 ||
                       !(floating && f.BitsPerSample==32 || encoding==WaveFormatEncoding.Pcm && f.BitsPerSample is 16 or 24 or 32))
                        throw new InvalidDataException("Cần WAV 48 kHz, PCM 16/24/32 hoặc float 32, tối đa 18 kênh.");
                    tracks.Add(new(reader,Channels,size,floating,new byte[Block*f.BlockAlign]));
                    Frames=Math.Max(Frames,reader.Length/f.BlockAlign);
                    for(int i=1;i<=f.Channels;i++)
                        labels.Add(Path.GetFileNameWithoutExtension(path)+(f.Channels>1?$" [{i}]":""));
                }
                catch{reader.Dispose();throw;}
            }
            if(Channels==0)throw new InvalidDataException("Chưa chọn bản thu.");
        }
        catch{Dispose();throw;}
    }
    public void Seek(long frame)
    {
        if(frame<0 || frame>Frames)throw new ArgumentOutOfRangeException(nameof(frame));
        foreach(var track in tracks)
            track.Reader.Position=Math.Min(track.Reader.Length,frame*track.Reader.WaveFormat.BlockAlign);
        Position=frame;
    }
    public int Read(Span<float> samples)
    {
        int count=(int)Math.Min(Block,Frames-Position);
        samples[..(count*Channels)].Clear();
        foreach(var track in tracks)
        {
            var r=track.Reader;
            int bytes=(int)Math.Min(r.Length-r.Position,count*r.WaveFormat.BlockAlign);
            int read=0;
            while(read<bytes)
            {
                int n=r.Read(track.Buffer,read,bytes-read);
                if(n<=0)throw new EndOfStreamException("Bản thu bị thiếu dữ liệu.");
                read+=n;
            }
            int offset=0;
            for(int frame=0;offset<bytes;frame++)
            for(int ch=0;ch<r.WaveFormat.Channels;ch++,offset+=track.Bytes)
            {
                var b=track.Buffer.AsSpan(offset,track.Bytes);
                float v=track.Bytes switch{
                    2=>BinaryPrimitives.ReadInt16LittleEndian(b)/32768f,
                    3=>((b[0]<<8)|(b[1]<<16)|(b[2]<<24))/2147483648f,
                    _=>track.Floating?BinaryPrimitives.ReadSingleLittleEndian(b):BinaryPrimitives.ReadInt32LittleEndian(b)/2147483648f};
                if(!float.IsFinite(v))throw new InvalidDataException("Bản thu có mẫu âm không hợp lệ.");
                samples[frame*Channels+track.Offset+ch]=Math.Clamp(v,-1,1);
            }
        }
        Position+=count;
        return count;
    }
    public void Dispose(){foreach(var t in tracks)t.Reader.Dispose();}
}
