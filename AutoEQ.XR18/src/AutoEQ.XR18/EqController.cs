using System.Text.Json;
using AutoEQ.Domain;
using AutoEQ.DSP;

[assembly:System.Runtime.CompilerServices.InternalsVisibleTo("AutoEQ.XR18.Tests")]
[assembly:System.Runtime.CompilerServices.InternalsVisibleTo("AutoEQ.Calibration.Tests")]
namespace AutoEQ.XR18;

public enum EqAction { Apply, Undo, Restore, Recover, Recall }
internal record Pending(EqState Last,string? Key,float Requested);
internal record Journal(Mixer Device,SpeakerPath Path,List<EqState> History,Pending? Pending);
public sealed record EqReview(EqAction Action,EqState Before,EqState Target,EqSettings? Limits);

public sealed partial class EqController
{
    private readonly Mixer device;
    private readonly EqProtocol protocol;
    private readonly IEqWire wire;
    private readonly string file;
    private EqReview? approved;
    private Journal? reviewed;
    internal SpeakerPath Output=>protocol.Output;
    public bool RecoveryNeeded { get; private set; }
    public string SnapshotFile => file;

    public EqController(Mixer device,SpeakerPath path) : this(device,path,
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AutoEQ","XR18"),
        new EqWire(device,new EqProtocol(path))) { }

    internal EqController(Mixer device,SpeakerPath path,string folder,IEqWire wire)
    {
        this.device=device;
        protocol=new(path);
        this.wire=wire;
        if (!System.Net.IPAddress.TryParse(device.Address,out var ip) ||
            ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork ||
            !device.Model.Equals("XR18",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Cần kết nối IPv4 đến XR18.");
        Directory.CreateDirectory(folder);
        file=Path.Combine(folder,$"{ip}-{path}.json");
    }

    private void Log(EqAction action,string stage,string? key=null,float? raw=null) =>
        Console.WriteLine(JsonSerializer.Serialize(new { Time=DateTimeOffset.UtcNow,device.Address,
            Output=protocol.Output.ToString(),Action=action.ToString(),stage,key,raw }));

    private FileStream Lock() => new(file+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    private void Save(Journal journal)
    {
        string temp = file+".new";
        using (var stream = new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None))
        {
            JsonSerializer.Serialize(stream,journal);
            stream.Flush(true);
        }
        File.Move(temp,file,true);
    }

    private void Validate(EqState state)
    {
        if (state?.Values==null || state.Values.Count!=protocol.Keys.Count) throw new InvalidDataException("Bản lưu EQ chưa đầy đủ.");
        foreach (var key in protocol.Keys)
        {
            if (!state.Values.TryGetValue(key,out var value)) throw new InvalidDataException("Thiếu trường EQ.");
            protocol.Check(key,value);
        }
    }

    private Journal Load()
    {
        var j=JsonSerializer.Deserialize<Journal>(File.ReadAllBytes(file));
        if (j?.Device!=device || j.Path!=protocol.Output || j.History is not {Count:>0})
            throw new IOException("Bản lưu không khớp. Kiểm tra IP, tên, phiên bản và ngõ ra.");
        foreach (var state in j.History) Validate(state);
        if (j.Pending is {} p)
        {
            Validate(p.Last);
            if (p.Key!=null) protocol.Check(p.Key,p.Requested);
        }
        RecoveryNeeded=j.Pending!=null;
        return j;
    }

    private async Task<EqState> Scan(CancellationToken token)
    {
        await wire.Identify(token);
        var values = new Dictionary<string,float>();
        foreach (var key in protocol.Keys) values.Add(key,await wire.Read(key,token));
        var state = new EqState(values);
        Validate(state);
        return state;
    }

    public async Task<EqState> ReadAsync(CancellationToken token)
    {
        approved=null;
        using var guard=Lock();
        var state=await Scan(token);
        RecoveryNeeded=File.Exists(file) && Load().Pending!=null;
        return state;
    }

    public async Task<EqState> SnapshotAsync(CancellationToken token)
    {
        approved=null;
        using var guard=Lock();
        var state=await Scan(token);
        Eligible(state);
        if (File.Exists(file))
        {
            var existing=Load();
            if (existing.Pending!=null || existing.History.Count!=1 || !state.Same(existing.History[0]))
                throw new IOException("Bản gốc đã tồn tại và được giữ nguyên.");
        }
        if (!state.Same(await Scan(token))) throw new IOException("EQ thay đổi trong lúc lưu.");
        Save(new(device,protocol.Output,[state.Copy()],null));
        return state;
    }

    private static void Eligible(EqState s)
    {
        if (s.Values.GetValueOrDefault("mode")!=0) throw new IOException("Đang dùng GEQ/TEQ. Không hỗ trợ đổi chế độ.");
        if (s.Linked) throw new IOException("Đường đang liên kết stereo. Đã khóa ghi.");
    }

    private static void CheckBudget(EqState original, EqState target, EqSettings? settings)
    {
        var added=new List<Peq>();
        for (int i=1;i<=original.Bands;i++)
        {
            if (!original.Flat(i))
            {
                foreach (string key in new[]{"type","f","q","g"})
                    if (original.Values[$"{i}/{key}"]!=target.Values[$"{i}/{key}"])
                        throw new IOException("Bộ lọc hiện tại đã thay đổi. Kiểm tra bàn trộn.");
                continue;
            }
            if (target.Flat(i)) continue;
            var f=target.Band(i);
            if (target.Type(i)!=2 || f.Q<.5-1e-5 || f.Q>8+1e-5 || f.Gain < -6.00001 || f.Gain>2.00001)
                throw new IOException("Bộ lọc vượt giới hạn an toàn của PEQ.");
            added.Add(f with {Gain=Math.Clamp(f.Gain,-6,2),Q=Math.Clamp(f.Q,.5,8)});
        }
        if (!PeqOptimizer.WithinBudget(added.ToArray(),settings?.MaxCut??6,settings?.MaxBoost??2))
            throw new IOException("Tổng hiệu chỉnh vượt giới hạn. Khôi phục hoặc giảm mức đề xuất.");
    }

    private EqState Add(EqState current,Peq[] filters,EqSettings settings,bool lift)
    {
        if(protocol.Output.Channel()>0 || protocol.Output==SpeakerPath.AuxStereo)
        {
            (settings with {Path=SpeakerPath.MainLR}).Validate();
            if(current.Values["on"]!=1 || filters.Any(f=>(f.Gain>=0 && !(lift && f.Gain==.5 && filters.Length==1)) || f.Gain< -2) ||
                Enumerable.Range(1,current.Bands).Count(i=>current.Type(i)==2 && current.Flat(i))<filters.Length)
                throw new IOException("Cần EQ bật và dải PEQ phẳng để cắt trên kênh.");
        }
        else settings.Validate();
        if (settings.Path!=protocol.Output || filters.Length<1 || filters.Length>settings.Bands)
            throw new IOException("Thiếu đề xuất hoặc đề xuất không tương thích.");
        int[] slots=Enumerable.Range(1,current.Bands).Where(current.Flat).OrderBy(i=>current.Type(i)==2?0:1).ToArray();
        if (slots.Length<filters.Length || current.Values["on"]==0 && slots.Length!=current.Bands)
            throw new IOException("Thiếu dải phẳng hoặc đang bỏ qua bộ lọc có hiệu lực. Các bộ lọc hiện tại được giữ nguyên.");
        var next=current.Copy();
        for (int n=0;n<filters.Length;n++)
        {
            var f=filters[n];
            if (!(f.Hz>=settings.LowHz && f.Hz<=settings.HighHz && f.Gain>=-settings.MaxCut &&
                f.Gain<=settings.MaxBoost && f.Gain!=0 && f.Q>=settings.MinQ && f.Q<=settings.MaxQ))
                throw new IOException("Đề xuất vượt giới hạn đã chọn.");
            int i=slots[n];
            next.Values[$"{i}/type"]=2;
            next.Values[$"{i}/f"]=EqProtocol.Encode(f.Hz,"f");
            next.Values[$"{i}/q"]=EqProtocol.Encode(f.Q,"q");
            next.Values[$"{i}/g"]=EqProtocol.Encode(f.Gain,"g");
            // Keep already matching hardware detents to avoid issuing ineffective writes.
            var existing=current.Band(i);
            if (existing.Hz>=settings.LowHz && existing.Hz<=settings.HighHz &&
                EqProtocol.Matches($"{i}/f",next.Values[$"{i}/f"],current.Values[$"{i}/f"]))
                next.Values[$"{i}/f"]=current.Values[$"{i}/f"];
            if (current.Type(i)==2 && existing.Q>=settings.MinQ && existing.Q<=settings.MaxQ &&
                EqProtocol.Matches($"{i}/q",next.Values[$"{i}/q"],current.Values[$"{i}/q"]))
                next.Values[$"{i}/q"]=current.Values[$"{i}/q"];
        }
        next.Values["on"]=1;
        return next;
    }

    private static bool Recoverable(EqState live,Pending p) => live.Same(p.Last) ||
        p.Key!=null && live.Values.All(x=>x.Key==p.Key ? EqProtocol.Matches(x.Key,p.Requested,x.Value)
                                                       : p.Last.Values[x.Key]==x.Value);

    public Task<EqReview> PrepareAsync(EqAction action,Peq[] filters,EqSettings? settings,CancellationToken token)
        =>PrepareCore(action,filters,settings,token,false);

    internal Task<EqReview> PrepareLift(BandSource source,CancellationToken token)
        =>PrepareCore(EqAction.Apply,[source.LiveLift],new EqSettings(source.Path,50,12000,new(),MaxBoost:.5),token,true);

    private async Task<EqReview> PrepareCore(EqAction action,Peq[] filters,EqSettings? settings,CancellationToken token,bool lift)
    {
        approved=null;
        using var guard=Lock();
        var live=await Scan(token);
        Eligible(live);
        Journal j=File.Exists(file)?Load():new(device,protocol.Output,[live.Copy()],null);
        if (j.Pending!=null)
        {
            if (action!=EqAction.Recover) throw new IOException("Thao tác chưa hoàn tất. Kiểm tra mục Phục hồi trước.");
            if (!Recoverable(live,j.Pending)) throw new IOException("Có thay đổi ngoài dự kiến. Đối chiếu thủ công trước khi phục hồi.");
        }
        else if (!live.Same(j.History[^1])) throw new IOException("Bàn trộn khác lịch sử đã xác minh. Đối chiếu các chỉnh sửa bên ngoài trước.");
        EqState target=action switch
        {
            EqAction.Apply when settings!=null => Add(live,filters,settings,lift),
            EqAction.Undo when j.History.Count>1 => j.History[^2].Copy(),
            EqAction.Restore when j.History.Count>1 => j.History[0].Copy(),
            EqAction.Recover when j.Pending!=null => j.History[^1].Copy(),
            _ => throw new IOException("Không có đề xuất hoặc thay đổi đã lưu phù hợp với thao tác này.")
        };
        Eligible(target);
        var limits=action==EqAction.Apply ? settings : null;
        CheckBudget(j.History[0],target,limits);
        reviewed=j;
        // Keep private copies so modifying the displayed review cannot change a transaction.
        approved=new(action,live.Copy(),target.Copy(),limits);
        return new(action,live,target,limits);
    }

    // Only saved PEQ corrections on the same original desk state may be recalled.
    public async Task<EqReview> PrepareRecallAsync(Mixer owner,EqState original,EqState saved,CancellationToken token)
    {
        approved=null;
        if (owner!=device) throw new IOException("Hồ sơ thuộc bàn trộn khác.");
        Validate(original);
        Validate(saved);
        Eligible(original);
        Eligible(saved);
        CheckBudget(original,saved,null);
        if (saved.Values["on"]!=original.Values["on"] &&
            (saved.Values["on"]!=1 || !Enumerable.Range(1,original.Bands).All(original.Flat)))
            throw new IOException("Thay đổi trạng thái bỏ qua EQ không an toàn.");
        using var guard=Lock();
        var live=await Scan(token);
        Eligible(live);
        var j=File.Exists(file)?Load():new Journal(device,protocol.Output,[live.Copy()],null);
        if (j.Pending!=null || !j.History[0].Same(original) || !live.Same(j.History[^1]))
            throw new IOException("Phục hồi giao dịch EQ dở dang hoặc đối chiếu EQ gốc với EQ hiện tại trước.");
        reviewed=j;
        approved=new(EqAction.Recall,live.Copy(),saved.Copy(),null);
        return new(EqAction.Recall,live,saved.Copy(),null);
    }

    private static IEnumerable<(string Key,float Value)> Steps(EqState before,EqState target)
    {
        var neutral=before.Copy();
        // Clear outgoing bells before retuning so profile changes cannot stack active filters.
        for (int i=1;i<=before.Bands;i++)
        {
            string gain=$"{i}/g";
            if (before.Type(i)==2 && before.Values[gain]!=.5f &&
                new[]{"type","f","q"}.Any(k=>before.Values[$"{i}/{k}"]!=target.Values[$"{i}/{k}"]))
                neutral.Values[gain]=.5f;
        }
        foreach (var key in Changes(before,neutral)) yield return (key,neutral.Values[key]);
        foreach (var key in Changes(neutral,target)) yield return (key,target.Values[key]);
    }

    internal static IEnumerable<string> Changes(EqState from,EqState to)
    {
        var keys=from.Values.Keys.Where(k=>from.Values[k]!=to.Values[k]);
        return keys.OrderBy(k=> k=="on" ? (to.Values[k]==0 ? 0 : 6) :
            k.EndsWith("/g",StringComparison.Ordinal) ? (to.Values[k]==.5f ? 1 : to.Values[k]<.5f ? 4 : 5) :
            k.EndsWith("/type",StringComparison.Ordinal)?2:3).ThenBy(k=>k,StringComparer.Ordinal);
    }

    public async Task<EqState> CommitAsync(EqReview review,bool confirmed,CancellationToken token)
    {
        var plan=approved;
        approved=null;
        if (!confirmed || plan==null || reviewed==null || plan.Action!=review.Action ||
            !plan.Before.Same(review.Before) || !plan.Target.Same(review.Target))
            throw new InvalidOperationException("Cần xác nhận lại đúng bản xem trước.");
        using var guard=Lock();
        var j=reviewed;
        if (File.Exists(file))
        {
            if (JsonSerializer.Serialize(Load())!=JsonSerializer.Serialize(j)) throw new IOException("Bản lưu đã thay đổi. Kiểm tra lại.");
        }
        else if (j.History.Count!=1 || j.Pending!=null) throw new IOException("Thiếu bản lưu.");
        var expected=await Scan(token);
        if (!expected.Same(plan.Before)) throw new IOException("EQ thay đổi sau khi xem trước. Chưa gửi lệnh ghi.");
        token.ThrowIfCancellationRequested();
        Save(j with {Pending=new(expected,null,0)});
        RecoveryNeeded=true;
        Log(plan.Action,"begin");
        foreach (var (key,wanted) in Steps(plan.Before,plan.Target))
        {
            token.ThrowIfCancellationRequested();
            var check=await Scan(token);
            if (!check.Same(expected)) throw new IOException("EQ đang được chỉnh ở nơi khác. Đã dừng ghi.");
            Save(j with {Pending=new(expected,key,wanted)});
            token.ThrowIfCancellationRequested();
            Log(plan.Action,"send",key,wanted);
            if(protocol.Keys.FirstOrDefault(EqProtocol.IsLink) is string link && await wire.Read(link,token)!=0)
                throw new IOException("Phát hiện ghép stereo ngay trước khi ghi. Đã dừng.");
            await wire.Write(key,wanted,token);
            float actual=await wire.Read(key,token);
            if (actual==expected.Values[key] || (plan.Action==EqAction.Apply ?
                !EqProtocol.Matches(key,wanted,actual) : actual!=wanted))
                throw new IOException($"Giá trị đọc lại không khớp tại {key}.");
            Log(plan.Action,"verified",key,actual);
            expected.Values[key]=actual;
            Save(j with {Pending=new(expected,null,0)});
            if (plan.Action==EqAction.Apply)
            {
                var projected=plan.Target.Copy();
                foreach (var item in expected.Values.Where(x=>x.Value!=plan.Before.Values[x.Key]))
                    projected.Values[item.Key]=item.Value;
                CheckBudget(j.History[0],projected,plan.Limits);
                if (plan.Limits is {} limits)
                {
                    for (int i=1;i<=projected.Bands;i++)
                    {
                        if (!plan.Before.Flat(i) || projected.Flat(i)) continue;
                        var f=projected.Band(i);
                        if (f.Hz<limits.LowHz-.001 || f.Hz>limits.HighHz+.001 ||
                            f.Q<limits.MinQ-.00001 || f.Q>limits.MaxQ+.00001)
                            throw new IOException("Tần số hoặc Q sau khi làm tròn vượt giới hạn đã chọn.");
                    }
                }
            }
        }
        var final=await Scan(token);
        if (!final.Same(expected)) throw new IOException("Kết quả đọc lại cuối cùng không khớp.");
        token.ThrowIfCancellationRequested();
        if (plan.Action==EqAction.Apply) j.History.Add(final.Copy());
        if (plan.Action==EqAction.Recall && !final.Same(plan.Before))
        {
            if (final.Same(j.History[0])) j.History.RemoveRange(1,j.History.Count-1);
            else j.History.Add(final.Copy());
        }
        if (plan.Action==EqAction.Undo) j.History.RemoveAt(j.History.Count-1);
        if (plan.Action==EqAction.Restore) j.History.RemoveRange(1,j.History.Count-1);
        Save(j with {Pending=null});
        RecoveryNeeded=false;
        Log(plan.Action,"complete");
        return final;
    }
}
