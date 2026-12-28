namespace AutoEQ.Domain;

public enum InstrumentGroup { Voice,Drums,Strings,Keys,Brass,Playback,Unknown }

public readonly record struct ChannelIdentity(Instrument Role,string Name,InstrumentGroup Group)
{
    public const int NameLimit=24;
    public static bool ValidName(string? name)=>name is {Length:<=NameLimit} && !name.Any(char.IsControl);

    public static ChannelIdentity Resolve(Instrument manual,Instrument detected,string alias)
    {
        if(!ValidName(alias) || !Enum.IsDefined(manual) || !Enum.IsDefined(detected))
            throw new ArgumentException("Tên kênh hoặc vai trò không hợp lệ.");
        var role=manual==Instrument.Unknown?detected:manual;
        var group=role switch
        {
            Instrument.Lead or Instrument.Backing or Instrument.Speech=>InstrumentGroup.Voice,
            Instrument.Kick or Instrument.Snare or Instrument.Cymbals=>InstrumentGroup.Drums,
            Instrument.Bass or Instrument.Acoustic or Instrument.Electric=>InstrumentGroup.Strings,
            Instrument.Keys=>InstrumentGroup.Keys,
            Instrument.Brass=>InstrumentGroup.Brass,
            Instrument.Playback=>InstrumentGroup.Playback,
            _=>InstrumentGroup.Unknown
        };
        return new(role,string.IsNullOrWhiteSpace(alias)?role.Name():alias.Trim(),group);
    }
}
