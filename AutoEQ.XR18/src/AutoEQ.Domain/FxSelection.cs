namespace AutoEQ.Domain;

// Slots are deliberately preloaded. Switching a program would reset its other parameters.
public sealed record FxSelection(int Reverb,int Delay,int Feedback)
{
    public static string Name(int slot)=>slot switch
    {
        1=>"Hall",2=>"Room",3=>"Stereo Delay",4=>"Triple Delay",_=>"Tắt"
    };
    public string Show=>$"{Name(Reverb)} • {Name(Delay)} • Feedback ≤ {Feedback}%";
    public static FxSelection? Choose(Genre genre,Instrument role,VocalActivity activity,FxAcoustics env)
    {
        if(activity==VocalActivity.Unknown)return null;
        if(activity==VocalActivity.Speech || role==Instrument.Speech)return new(2,0,0);
        if(activity!=VocalActivity.Singing || role is not (Instrument.Lead or Instrument.Backing) ||
           env.Bpm is not (>=60 and <=180) || env.Tail is not (>=0 and <=1))return null;
        bool backing=role==Instrument.Backing;
        bool longRoom=env.Tail>=.45;
        bool fast=env.Bpm>=125;
        int budget=genre switch
        {
            Genre.Ballad=>20,Genre.Bolero=>15,Genre.Pop=>15,Genre.Acoustic=>10,Genre.Rock=>10,
            _=>throw new ArgumentOutOfRangeException(nameof(genre))
        };
        bool wide=!backing && !longRoom && !fast;
        return new(wide && genre is Genre.Ballad or Genre.Bolero?1:2,
            wide && genre is Genre.Ballad or Genre.Pop?4:3,
            Math.Max(0,budget-(backing?5:0)-(longRoom?10:0)-(fast?5:0)));
    }
}

// Each microphone has independent send ceilings. Timing and feedback belong to the slot.
public sealed record VocalFxPlan(FxSelection Pick,int DecayMs,double? TimeMs,double ReverbDb,double DelayDb)
{
    public VocalFxPlan Adapt(Feel mood,FxAcoustics room)
    {
        if(Pick.Delay==0 || room.Tail==null)return this;
        bool crowded=room.Tail>=.45;
        int shift=mood switch{Feel.Gentle when !crowded=>150,Feel.Energetic=>-150,_=>0};
        int cap=Pick.Reverb==2?1500:2500;
        return this with{
            DecayMs=Math.Clamp(DecayMs+shift,700,cap),
            ReverbDb=Math.Max(-40,ReverbDb-(crowded?2:mood==Feel.Energetic?1:0)),
            DelayDb=Math.Max(-40,DelayDb-(crowded?3:mood==Feel.Gentle?2:0)),
            TimeMs=mood==Feel.Energetic && TimeMs>=240?TimeMs/2:TimeMs
        };
    }

    public static VocalFxPlan? Choose(Genre genre,Instrument role,VocalActivity state,FxAcoustics room,VoiceSpace space)
    {
        var pick=FxSelection.Choose(genre,role,state,room);
        if(pick==null)return null;
        if(pick.Delay==0)return new(pick,700,null,-30,-40);
        var recipe=FxRecipe.Choose(genre,role,space,room);
        double seconds=recipe.Seconds-(role==Instrument.Backing?.2:0);
        if(pick.Reverb==2)seconds=Math.Min(seconds,1.5);
        int decay=(int)Math.Round(Math.Max(.7,seconds)*1000);
        double wet=recipe.Target-(room.Bpm>=125?1:0);
        double echo=wet-(role==Instrument.Backing?10:8)-(room.Tail>=.45?2:0);
        return new(pick,decay,recipe.DelayMs,wet,Math.Max(-40,echo));
    }
    public string Show=>$"{Pick.Show} • Decay {DecayMs} ms • gửi {ReverbDb:F0} dB"+
        (TimeMs is {} time?$" • Time {time:F0} ms • gửi {DelayDb:F0} dB":"");
}
