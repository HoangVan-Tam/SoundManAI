namespace AutoEQ.Domain;

public enum VoiceIssue { Neutral, Mud, Thin, Harsh, Dull, Sibilance, Plosive }
public enum VoiceSpace { Natural, Dry, Spacious }

public sealed record VoiceSample(double Pitch,double Body,double Presence,int Sizzle,int Pops,double Crest)
{
    public string Register=>Pitch<=0?"chưa rõ cao độ":$"{Pitch:F0} Hz • {(Pitch<150?"trầm":Pitch<240?"trung":"cao")}";
    public VoiceIssue Issue=>Pops>=3?VoiceIssue.Plosive:Sizzle>=4?VoiceIssue.Sibilance:
        Presence>4?VoiceIssue.Harsh:Body>9?VoiceIssue.Mud:Body< -10?VoiceIssue.Thin:
        Presence< -14?VoiceIssue.Dull:VoiceIssue.Neutral;
    public string Describe=>$"{Register} • {VoicePlan.Target(Issue).Why} • xì {Sizzle} • bật hơi {Pops}";
}

public sealed record VoicePlan(VoiceIssue Focus,VoiceSpace Space,bool Confirmed,bool Dynamic,bool RoomBusy)
{
    public static (int Hz,double Q,string Why) Target(VoiceIssue issue)=>issue switch
    {
        VoiceIssue.Mud=>(300,1.5,"giọng đục"),
        VoiceIssue.Thin=>(220,1.2,"giọng mỏng"),
        VoiceIssue.Harsh=>(3200,1.8,"giọng chói"),
        VoiceIssue.Dull=>(2500,1.4,"thiếu rõ lời"),
        VoiceIssue.Sibilance=>(6800,2.5,"nghi xì S/SH"),
        VoiceIssue.Plosive=>(125,1.8,"nghi bật hơi"),
        _=>(1500,1.4,"chưa có dải cần chỉnh")
    };
    public bool Allows(double excess)=>Confirmed && Focus!=VoiceIssue.Neutral &&
        (Focus is VoiceIssue.Thin or VoiceIssue.Dull?excess is >=-6 and <=-3:excess>=3);
    public double Wet(Instrument role)=>Math.Clamp((role.Send()??-20)+
        (Space==VoiceSpace.Dry?-5:Space==VoiceSpace.Spacious?1:0)-
        (RoomBusy || Focus is VoiceIssue.Mud or VoiceIssue.Sibilance or VoiceIssue.Plosive?3:0),-28,-18);
}
