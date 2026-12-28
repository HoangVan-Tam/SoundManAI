using AutoEQ.Domain;

namespace AutoEQ.XR18;

public enum MonitorFocus { Self,Voice,Rhythm }
public sealed record PersonalMonitor(string Member,int Channel,MonitorFocus Focus)
{
    public float[] Balance(ConsoleMix mixer,int bus,Instrument[] roles,double[] inputDb)
    {
        if(bus is <0 or >=6 || Channel is <1 or >16 || roles.Length!=16 || inputDb.Length!=16 ||
           !Enum.IsDefined(Focus) || string.IsNullOrWhiteSpace(Member))throw new ArgumentException();
        var before=new float[16];
        for(int i=0;i<16;i++)before[i]=mixer.Send(i,bus);
        for(int i=0;i<16;i++)
        {
            bool priority=Focus switch{
                MonitorFocus.Voice=>roles[i] is Instrument.Lead or Instrument.Backing,
                MonitorFocus.Rhythm=>roles[i] is Instrument.Kick or Instrument.Snare or Instrument.Bass,
                _=>false};
            double target=i+1==Channel?-24:priority?-27:roles[i]==Instrument.Lead?-30:-36;
            double level=inputDb[i];
            // Do not open unknown or inactive sources. Cap every post-fader send.
            float send=level is >=-55 and <=0 && (roles[i]!=Instrument.Unknown || i+1==Channel)
                ?BandLevels.Raw(Math.Clamp(target+15-Math.Max(0,level+30)*.5,-45,-9)):0;
            mixer.SetSend(i,bus,send);
        }
        return before;
    }
}
