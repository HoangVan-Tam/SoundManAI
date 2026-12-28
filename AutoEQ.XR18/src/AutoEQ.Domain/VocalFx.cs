namespace AutoEQ.Domain;
public enum Genre { Ballad,Bolero,Acoustic,Pop,Rock }
public enum VocalActivity { Unknown,Speech,Singing }
public sealed record FxAcoustics(double Bpm,double? Tail)
{
    public string Room=>Tail==null?"chưa rõ đuôi âm":$"đuôi phòng {Tail:F2} s";
}
public sealed record FxRecipe(string Reverb,double Seconds,double? DelayMs,double Target)
{
    public static FxRecipe Choose(Genre genre,Instrument role,VoiceSpace space,FxAcoustics room)
    {
        var (name,seconds,beats,wet)=genre switch
        {
            Genre.Ballad=>("Hall",2.2,.75,-19),
            Genre.Bolero=>("Hall",1.9,.75,-20),
            Genre.Acoustic=>("Room",1.2,.5,-23),
            Genre.Pop=>("Plate",1.5,.5,-21),
            Genre.Rock=>("Plate",1.1,.25,-22),
            _=>throw new ArgumentOutOfRangeException(nameof(genre))
        };
        if(role==Instrument.Speech)return new("Room",.7,null,-30);
        if(role is not (Instrument.Lead or Instrument.Backing))throw new ArgumentException("Chỉ dùng cho hát chính, hát bè hoặc MC.");
        int width=space==VoiceSpace.Dry?-1:space==VoiceSpace.Spacious?1:0;
        double tail=room.Tail??.25;
        if(tail>=.45)name="Room";
        double decay=Math.Clamp(seconds+.2*width-.85*tail,.7,2.5);
        double target=Math.Clamp(wet+2*width-(role==Instrument.Backing?2:0)-(tail>=.45?3:0),-29,-18);
        return new(name,decay,room.Bpm is >=60 and <=180?60000*beats/room.Bpm:null,target);
    }
    public string Show=>$"{Reverb} {Seconds:F2} s • Delay {(DelayMs is {} d?$"{d:F0} ms":"tắt / chưa rõ nhịp")} • mốc gửi {Target:F0} dB";
}
public enum Feel { Neutral, Gentle, Energetic }
public sealed record FxCue(int Channel,VocalActivity Activity,double Target)
{
    public Feel Mood {get;init;}
    public bool Pause {get;init;}
    public double SendCut {get;init;}
}
