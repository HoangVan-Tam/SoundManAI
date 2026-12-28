using AutoEQ.Domain;

namespace AutoEQ.Audio;

public sealed record RoomReading(double Low,double Mid,double High,double PeakHz,double PeakDb,double? Tail)
{
    public static RoomReading? From(IEnumerable<MusicBin> bins,double? tail)
    {
        var valid=bins.Where(b=>b.Valid && double.IsFinite(b.Db) && b.Hz is >=100 and <=10000).ToArray();
        if(valid.Length<100)return null;
        double[] bands=new double[3];
        int[] edges=[100,400,2000,10001];
        for(int i=0;i<3;i++)
        {
            var values=valid.Where(b=>b.Hz>=edges[i] && b.Hz<edges[i+1]).Select(b=>b.Db).Order().ToArray();
            if(values.Length<8)return null;
            bands[i]=values[values.Length/2];
        }
        double baseline=valid.Select(b=>b.Db).Order().ElementAt(valid.Length/2);
        var peaks=valid.GroupBy(b=>(int)Math.Floor(12*Math.Log2(b.Hz))).Where(g=>g.Count()>=3)
            .Select(g=>(Hz:g.Average(b=>b.Hz),Db:g.Average(b=>b.Db)-baseline)).OrderByDescending(g=>g.Db).FirstOrDefault();
        return new(bands[0],bands[1],bands[2],peaks.Hz,peaks.Db,tail);
    }

    public string Summary=>(PeakDb>=3?$"Cộng hưởng nghi ngờ {PeakHz:F0} Hz (+{PeakDb:F1} dB)":"Chưa thấy đỉnh ≥3 dB")
        +(Tail is double t?$" • Đuôi vang {t:F2} s":" • Chờ khoảng nghỉ để đo vang");

    public string Compare(RoomReading empty)
    {
        string Diff(double db)=>db.ToString("+0.0;-0.0;0");
        return $"So với phòng trống • Trầm {Diff(Low-empty.Low)} / Trung {Diff(Mid-empty.Mid)} / Cao {Diff(High-empty.High)} dB"+
            (Tail is double t && empty.Tail is double e?$" • Vang {t-e:+0.00;-0.00;0} s":"");
    }
}

public sealed record StyleHint(Genre Genre,string Advice)
{
    public static StyleHint? Detect(IEnumerable<Instrument> parts,double bpm)
    {
        var band=parts.Where(p=>p is not (Instrument.Unknown or Instrument.Speech)).ToHashSet();
        if(band.Count<2)return null;
        bool drums=band.Contains(Instrument.Kick) || band.Contains(Instrument.Snare);
        if(band.Contains(Instrument.Electric) && drums && bpm>=110)
            return new(Genre.Rock,"Giữ lực trống, dùng Plate ngắn");
        if(band.Contains(Instrument.Acoustic) && !drums && !band.Contains(Instrument.Electric))
            return new(Genre.Acoustic,"Giữ độ động, dùng Room nhẹ");
        if(bpm is not (>=60 and <=180))return null;
        if(bpm<=88 && band.Contains(Instrument.Acoustic) && band.Contains(Instrument.Bass))
            return new(Genre.Bolero,"Giữ giọng phía trước, Hall vừa");
        if(bpm<=90)return new(Genre.Ballad,"Ưu tiên giọng, Hall dài");
        return new(Genre.Pop,"Giữ nhịp rõ, Plate vừa");
    }
}
