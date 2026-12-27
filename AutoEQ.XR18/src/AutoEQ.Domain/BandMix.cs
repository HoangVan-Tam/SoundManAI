namespace AutoEQ.Domain;

public enum Instrument { Unknown,Lead,Backing,Kick,Snare,Bass,Acoustic,Electric,Keys,Cymbals,Brass,Playback,Speech }
public static class Instruments
{
    public static string Name(this Instrument kind)=>kind switch
    {
        Instrument.Lead=>"Hát chính",Instrument.Backing=>"Hát bè",Instrument.Kick=>"Trống kick",Instrument.Snare=>"Trống snare",
        Instrument.Bass=>"Bass",Instrument.Acoustic=>"Guitar mộc",Instrument.Electric=>"Guitar điện",Instrument.Keys=>"Keyboard",
        Instrument.Cymbals=>"Cymbal",Instrument.Brass=>"Kèn",Instrument.Playback=>"Nhạc nền",Instrument.Speech=>"MC",_=>"Chưa rõ"
    };
    public static int Offset(this Instrument kind)=>kind switch
    {
        Instrument.Lead=>0,Instrument.Speech=>0,Instrument.Backing=>-4,Instrument.Kick or Instrument.Bass=>-3,
        Instrument.Snare or Instrument.Electric or Instrument.Brass=>-5,Instrument.Cymbals=>-9,_=>-6
    };
    public static (int Hz,double Q,string Why) Tone(this Instrument kind)=>kind switch
    {
        Instrument.Lead or Instrument.Speech=>(300,1.5,"giảm giọng đục"),
        Instrument.Backing=>(400,1.4,"dành khoảng cho giọng chính"),
        Instrument.Kick=>(350,1.6,"giảm tiếng hộp"),
        Instrument.Snare=>(800,2,"giảm tiếng vang mũi"),
        Instrument.Bass=>(250,1.3,"giảm ù trầm trung"),
        Instrument.Acoustic=>(200,1.5,"giảm ù thân đàn"),
        Instrument.Electric=>(3200,1.7,"giảm cạnh gắt"),
        Instrument.Cymbals=>(8000,1.8,"giảm chói"),
        Instrument.Brass=>(2500,1.5,"dịu tiếng kèn"),
        _=>(2000,1.1,"nhường vùng rõ lời cho giọng hát")
    };
    public static double? Send(this Instrument kind)=>kind switch
    {
        Instrument.Lead=>-18,Instrument.Backing=>-20,Instrument.Snare=>-23,
        Instrument.Acoustic or Instrument.Brass=>-24,Instrument.Electric or Instrument.Keys=>-26,_=>null
    };
}
public sealed record BandSource(int Channel,Instrument Kind,double Level,double Peak,double Excess)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public VoicePlan? Voice {get;init;}
    [System.Text.Json.Serialization.JsonIgnore]
    public (int Hz,double Q,string Why) Tone=>Voice==null?Kind.Tone():VoicePlan.Target(Voice.Focus);
    public SpeakerPath Path=>Channel switch{17=>SpeakerPath.AuxStereo,>=1 and <=16=>SpeakerPath.Mic1+(Channel-1),_=>throw new ArgumentOutOfRangeException()};
    public string Label=>Channel==17?"Aux 17/18":$"CH {Channel:00}";
    public Peq LiveLift=>new(Tone.Hz,.5,Tone.Q);
    public Peq? Cut=>Excess>=3?new(Tone.Hz,Excess>=7?-2:-1,Tone.Q):null;
}
