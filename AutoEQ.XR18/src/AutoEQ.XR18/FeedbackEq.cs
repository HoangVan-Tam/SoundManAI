using AutoEQ.Domain;

namespace AutoEQ.XR18;

public static class FeedbackEq
{
    public static Peq Filter(double hz,int cut)
    {
        if(!(hz is >=120 and <=12000) || cut is <1 or >3)
            throw new ArgumentException("Chỉ cắt 1–3 dB trong khoảng 120–12.000 Hz.");
        return new Peq(hz,-cut,7.5);
    }

    public static async Task<EqReview> PrepareAsync(EqController desk,double hz,int cut,CancellationToken token)
    {
        var filter=Filter(hz,cut);
        var limits=new EqSettings(SpeakerPath.MainLR,100,12500,new(),1,6,0,7,8);
        var plan=await desk.PrepareAsync(EqAction.Apply,[filter],limits,token);
        if(plan.Before.Values["on"]!=1) throw new IOException("EQ LR đang tắt. Không tự bật EQ.");
        for(int i=1;i<=6;i++)
        {
            if(plan.Before.Flat(i) && !plan.Target.Flat(i) && plan.Before.Type(i)!=2)
                throw new IOException("Không có dải PEQ phẳng. Không đổi loại bộ lọc.");
            if(!plan.Before.Flat(i) && plan.Before.Type(i)==2 &&
                Math.Abs(Math.Log2(plan.Before.Band(i).Hz/hz))<1d/6)
                throw new IOException("Đã có PEQ gần tần số này. Kiểm tra dải hiện có trước khi cắt thêm.");
        }
        return plan;
    }
}
