using AutoEQ.Domain;

namespace AutoEQ.XR18;

public sealed partial class EqController
{
    public async Task<AutoSession> PreviewAutoAsync(int steps,CancellationToken token,bool anti=false)
    {
        if(anti && steps is <1 or >2) throw new ArgumentException("Chống hú chỉ cho phép 1–2 bước.");
        approved=null;
        if(!anti && protocol.Output!=SpeakerPath.MainLR || steps is <1 or >6)
            throw new ArgumentException("Chỉ hỗ trợ LR, tối đa 6 bước.");
        using var guard=Lock();
        var state=await Scan(token);
        Eligible(state);
        if(state.Values["on"]!=1 || !Enumerable.Range(1,state.Bands).Any(i=>state.Type(i)==2 && state.Flat(i)))
            throw new IOException("Cần bật PEQ trên đường đã chọn và có ít nhất một dải PEQ phẳng.");
        var original=state;
        if(File.Exists(file))
        {
            var j=Load();
            if(j.Pending!=null || !j.History[^1].Same(state))
                throw new IOException("Kiểm tra lịch sử hoặc Phục hồi trong EQ XR18 trước.");
            original=j.History[0];
        }
        if(!state.Same(await Scan(token))) throw new IOException("EQ thay đổi trong lúc đọc.");
        return new AutoSession(this,state,original,steps,anti);
    }

    public sealed class AutoSession
    {
        private readonly EqController desk;
        private readonly EqState start,original;
        private EqState expected;
        private readonly int limit;
        private readonly bool anti;
        private double Step=>anti?1:.5;
        private readonly HashSet<int> used=new();
        private bool armed,closed,busy;
        public int Steps {get;private set;}
        public EqState Initial=>start.Copy();
        public EqState Current=>expected.Copy();
        public Peq[] Cuts=>used.Select(expected.Band).ToArray();
        internal AutoSession(EqController desk,EqState state,EqState original,int steps,bool anti)
        {
            this.desk=desk;
            start=state.Copy();
            expected=state.Copy();
            this.original=original.Copy();
            limit=steps;
            this.anti=anti;
        }

        public async Task ArmAsync(bool approved,CancellationToken token)
        {
            if(!approved || armed || closed || busy) throw new InvalidOperationException("Phải duyệt phiên mới.");
            busy=true;
            try
            {
                var state=await desk.ReadAsync(token);
                if(desk.RecoveryNeeded || !state.Same(expected)) throw new IOException("EQ khác bản xem trước.");
                armed=true;
            }
            catch { closed=true; throw; }
            finally {busy=false;}
        }

        public void Stop(){closed=true;armed=false;}

        public Task<Peq> CutAsync(Peq proposal,CancellationToken token)=>CutTracked(proposal,token,null);

        internal async Task<Peq> CutTracked(Peq proposal,CancellationToken token,Action<EqReview>? beforeWrite,bool smart=false)
        {
            if(!armed || closed || busy || Steps>=limit) throw new InvalidOperationException("Phiên đã khóa hoặc hết ngân sách.");
            busy=true;
            try
            {
                if(smart && (!anti || !(proposal.Hz is >=120 and <=12000 && proposal.Gain is -1 or -.5 && proposal.Q is 6.5 or 7.5)))
                    throw new ArgumentException("Bộ lọc ngoài giới hạn thích ứng.");
                if(anti && !smart && !(proposal.Hz is >=120 and <=12000 && proposal.Gain==-1 && proposal.Q==7.5))
                    throw new ArgumentException("Chỉ cho phép cắt hú 1 dB, Q 7,5 từ 120 đến 12.000 Hz.");
                if(!anti && !(proposal.Hz is >=125 and <=8000 && proposal.Gain is >=-2 and <=-.5 && proposal.Q is >=1 and <=6))
                    throw new ArgumentException("Đề xuất ngoài giới hạn Live Auto EQ.");
                int slot=Enumerable.Range(1,expected.Bands).FirstOrDefault(i=>expected.Type(i)==2 && expected.Flat(i));
                foreach(int i in Enumerable.Range(1,expected.Bands))
                {
                    if(expected.Type(i)!=2 || expected.Flat(i)) continue;
                    var b=expected.Band(i);
                    double distance=Math.Abs(Math.Log2(b.Hz/proposal.Hz));
                    if(distance>=(anti?1d/6:.49)) continue;
                    if(anti || !used.Contains(i) || distance>.02)
                        throw new IOException("Gần bộ lọc đang dùng. Giữ nguyên và kiểm tra EQ đã chọn.");
                    slot=i;
                }
                if(slot==0 || (!used.Contains(slot) && used.Count>=3)) throw new IOException("Hết dải PEQ được phép dùng.");
                var target=expected.Copy();
                if(!used.Contains(slot))
                {
                    foreach(var field in new[]{"f","q"})
                    {
                        var key=$"{slot}/{field}";
                        var wanted=EqProtocol.Encode(field=="f"?proposal.Hz:proposal.Q,field);
                        if(!EqProtocol.Matches(key,wanted,expected.Values[key])) target.Values[key]=wanted;
                    }
                }
                double amount=smart?-proposal.Gain:Step;
                double gain=expected.Band(slot).Gain-amount;
                if(gain < -2.00001) throw new IOException("Đạt giới hạn 2 dB trên dải.");
                if(used.Where(i=>i!=slot).Sum(i=>-expected.Band(i).Gain)-gain > limit*Step+.00001)
                    throw new IOException("Bước tiếp theo vượt tổng mức cắt đã duyệt.");
                target.Values[$"{slot}/g"]=EqProtocol.Encode(gain,"g");
                var bounds=anti?new EqSettings(desk.protocol.Output,100,12500,new(),3,6,2,.5,8):new EqSettings(SpeakerPath.MainLR,120,8200,new(),3,6,2,.5,8);
                var plan=await desk.AutoPlan(expected,target,original,bounds,token);
                token.ThrowIfCancellationRequested();
                if(closed) throw new OperationCanceledException();
                beforeWrite?.Invoke(plan);
                var actual=await desk.CommitAsync(plan,true,token);
                double change=expected.Band(slot).Gain-actual.Band(slot).Gain;
                expected=actual;
                used.Add(slot);
                Steps++;
                if(Math.Abs(change-amount)>.051 || Cuts.Any(b=>b.Gain< -2.00001) ||
                   Cuts.Sum(b=>-b.Gain)>limit*Step+.00001)
                    throw new IOException("Nấc thực khác giới hạn. Đã dừng, kiểm tra và hoàn nguyên.");
                if(Steps==limit) Stop();
                return actual.Band(slot);
            }
            catch {Stop();throw;}
            finally {busy=false;}
        }

        public async Task RestoreAsync(bool confirmed,CancellationToken token)
        {
            if(!confirmed || !closed || busy || Steps==0) throw new InvalidOperationException("Dừng và xác nhận trước khi hoàn nguyên.");
            busy=true;
            try
            {
                var plan=await desk.PrepareRecallAsync(desk.device,original,start,token);
                if(!expected.Same(plan.Before)) throw new IOException("EQ đã thay đổi bên ngoài. Không ghi đè.");
                expected=await desk.CommitAsync(plan,true,token);
                Steps=0;
                used.Clear();
            }
            finally {busy=false;}
        }
    }

    private async Task<EqReview> AutoPlan(EqState expected,EqState target,EqState original,EqSettings limits,CancellationToken token)
    {
        approved=null;
        using var guard=Lock();
        var live=await Scan(token);
        var j=File.Exists(file)?Load():new Journal(device,protocol.Output,[live.Copy()],null);
        if(!expected.Same(live) || !j.History[0].Same(original) || !live.Same(j.History[^1]) || j.Pending!=null)
            throw new IOException("EQ hoặc lịch sử đã thay đổi. Dừng tự động.");
        CheckBudget(original,target,limits);
        reviewed=j;
        approved=new(EqAction.Apply,live.Copy(),target.Copy(),limits);
        return new(EqAction.Apply,live,target,limits);
    }
}
