namespace AutoEQ.XR18;

// Compare sustained input power with the opening passage, never with our own output.
public sealed class SectionTracker
{
    double? reference;
    int pending, confirmations, section;
    public double TrimDb {get; private set;}
    public string Label {get; private set;}="Chờ tín hiệu";

    public void Observe(double power)
    {
        if(!double.IsFinite(power) || power<=1e-6)
        {
            confirmations=section=0;
            Label="Khoảng nghỉ";
            return;
        }
        double level=10*Math.Log10(power);
        reference??=level;
        double delta=level-reference.Value;
        int next=delta>=5?1:delta<=-5?-1:
            section==1 && delta>3?1:section==-1 && delta< -3?-1:0;
        if(next!=pending){pending=next;confirmations=0;}
        if(confirmations<2)confirmations++;
        if(confirmations==2)section=next;
        Label=section switch{1=>"Cao trào",-1=>"Đoạn nhẹ",_=>"Ổn định"};
    }

    public double Advance(double maxStepDb)
    {
        double target=section==1?-1.5:0;
        TrimDb+=Math.Clamp(target-TrimDb,-maxStepDb,maxStepDb);
        return TrimDb;
    }
}
