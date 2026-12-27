namespace AutoEQ.Domain;
public static class VietnameseNames
{
    public static int Channel(this SpeakerPath p)=>p is >=SpeakerPath.Mic1 and <=SpeakerPath.Mic16 ? p-SpeakerPath.Mic1+1:0;
    public static int Bus(this SpeakerPath p)=>p==SpeakerPath.SubBus1?1:p is >=SpeakerPath.Bus2 and <=SpeakerPath.Bus6?p-SpeakerPath.Bus2+2:0;
    public static string Destination(this SpeakerPath p)=>p.Bus()>0?$"Bus {p.Bus()}"+(p.Bus()==1?" • kiểm tra Sub":""):p.Vi();
    public static string Vi(this SpeakerPath path) => path switch
    {
        SpeakerPath.MainLR => "Loa chính LR", SpeakerPath.SubBus1 => "Siêu trầm • Bus 1", SpeakerPath.Combined=>"Cả hai", SpeakerPath.AuxStereo=>"Aux 17/18",
        _ when path.Channel()>0=>$"Kênh mic {path.Channel():00}",
        _ when path.Bus()>0=>$"Bus {path.Bus()}",
        _=>throw new ArgumentOutOfRangeException(nameof(path))
    };
    public static string Vi(this FeatureKind kind) => kind switch
    {
        FeatureKind.Peak => "Đỉnh", FeatureKind.Dip => "Vùng lõm", _ => "Hố triệt tiêu được bảo vệ"
    };
}
