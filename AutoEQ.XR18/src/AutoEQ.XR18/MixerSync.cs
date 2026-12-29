using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Security.Cryptography;
using AutoEQ.Domain;

namespace AutoEQ.XR18;

// A single selected parameter per connection. Observation never schedules writes.
public sealed class MixerSync : IDisposable
{
    public sealed record Backup([property:JsonRequired] Mixer Device,[property:JsonRequired] string Path,
        [property:JsonRequired] float Before,[property:JsonRequired] float Target)
    {
        public string? Checksum {get;init;}
        internal string Digest()=>Convert.ToHexString(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(new{Device,Path,Before,Target})));
    }
    public bool CanRestore=>Pending is {} b && Value is float v && (v==b.Before || Matches(v,b.Target));
    public string RecoveryStatus=>Pending is not {} b?"":Value==null?"Cần đọc lại để đối chiếu bản lưu.":
        Value==b.Before?"Đã ở mức gốc. Xác nhận để đóng bản lưu.":
        CanRestore?"Khớp giá trị đã gửi. Có thể khôi phục.":"Giá trị khác bản lưu và mức đã gửi. Đã chặn khôi phục.";
    readonly EqWire reader;
    readonly Mixer device;
    readonly IPEndPoint peer;
    readonly string file;
    readonly CancellationTokenSource lifetime=new();
    long revision;
    bool busy;
    public SyncParameter Parameter {get;private set;}
    public float? Value {get;private set;}
    public Backup? Pending {get;private set;}
    public MixerSync(Mixer mixer,string folder):this(mixer,folder,10024){}
    internal MixerSync(Mixer mixer,string folder,int port)
    {
        device=mixer;
        peer=new(IPAddress.Parse(mixer.Address),port);
        reader=new(mixer,new EqProtocol(SpeakerPath.MainLR),port);
        Directory.CreateDirectory(folder);
        file=Path.Combine(folder,$"sync-{peer.Address}.json");
        if(File.Exists(file))
        {
            Pending=ReadBackup();
        }
        Parameter=Pending==null?SyncParameter.All[0]:SyncParameter.Find(Pending.Path)!;
    }
    Backup ReadBackup()
    {
        try
        {
            var data=JsonSerializer.Deserialize<Backup>(File.ReadAllBytes(file));
            if(data==null || data.Device!=device || string.IsNullOrEmpty(data.Path) ||
               SyncParameter.Find(data.Path) is not {} saved || data.Before==data.Target ||
               data.Checksum!=null && data.Checksum!=data.Digest())
                throw new InvalidDataException("Bản lưu sai thiết bị, thông số hoặc nội dung đã thay đổi.");
            saved.Encode(data.Before);
            saved.Encode(data.Target);
            return data;
        }
        catch(JsonException e){throw new InvalidDataException("Bản lưu hỏng hoặc thiếu trường.",e);}
    }
    void CheckFile()
    {
        if(Pending!=null && (!File.Exists(file) || ReadBackup()!=Pending))
            throw new IOException("Bản lưu đã đổi hoặc không còn. Đã dừng.");
    }
    void Store(Backup backup)
    {
        string tmp=file+"."+Guid.NewGuid()+".tmp";
        try
        {
            using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                JsonSerializer.Serialize(stream,backup);
                stream.Flush(true);
            }
            File.Move(tmp,file);
            Pending=backup;
            CheckFile();
        }
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    FileStream Hold()=>new(file+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    public void Select(SyncParameter parameter)
    {
        if(busy || Pending!=null)throw new InvalidOperationException("Hoàn tất phiên trước.");
        Parameter=parameter;
        Value=null;
        revision++;
    }
    public bool Observe(string path,IReadOnlyList<object>? values)
    {
        if(lifetime.IsCancellationRequested || path!=Parameter.Path)return false;
        float next;
        try{next=Parameter.Decode(values);}
        catch(InvalidDataException){return false;}
        if(next==Value)return false;
        Value=next;
        revision++;
        return true;
    }
    async Task<float> Read(CancellationToken token)=>
        Parameter.Decode((await reader.Query(Parameter.Path,token)).Values);
    public async Task Refresh()
    {
        if(busy)return;
        busy=true;
        long start=revision;
        try
        {
            var token=lifetime.Token;
            await reader.Identify(token);
            CheckFile();
            var current=await Read(token);
            if(start==revision)Value=current;
        }
        catch{Value=null;throw;}
        finally{busy=false;}
    }
    public Task Apply(float target,bool approved)=>Change(target,approved,false);
    internal Task SendMonitor(float target,CancellationToken token)=>Change(target,true,false,token);
    public Task Restore(bool approved)=>Change(Pending?.Before??throw new InvalidOperationException(),approved,true);
    public async Task Keep(bool approved)
    {
        if(!approved || busy || Pending==null || Value is not float expected || lifetime.IsCancellationRequested)
            throw new InvalidOperationException("Cần xác nhận trạng thái hiện tại.");
        using var hold=Hold();
        long start=revision;
        await Refresh();
        if(start!=revision || Value!=expected)
            throw new IOException("Thông số vừa đổi. Bản lưu vẫn được giữ.");
        CheckFile();
        File.Delete(file);
        Pending=null;
    }
    async Task Change(float target,bool approved,bool restore,CancellationToken permission=default)
    {
        if(!approved || busy || restore!=(Pending!=null) || Value is not float expected)
            throw new InvalidOperationException("Cần đọc và xác nhận lại trước khi ghi.");
        var packet=Parameter.Encode(target).Encode();
        var token=lifetime.Token;
        token.ThrowIfCancellationRequested();
        if(target==expected && !restore)return;
        using var hold=Hold();
        if(SessionSafety.Status(device) is {} reason)throw new IOException(reason);
        long start=revision;
        busy=true;
        try
        {
            await reader.Identify(token);
            float original=await Read(token);
            if(start!=revision || original!=expected)
                throw new IOException("Thông số vừa đổi bên ngoài. Đọc lại trước khi tiếp tục.");
            CheckFile();
            if(restore && original==target){File.Delete(file);Pending=null;return;}
            if(restore && !Matches(original,Pending!.Target))
                throw new IOException("Thông số đã đổi. Không ghi đè thay đổi bên ngoài.");
            permission.ThrowIfCancellationRequested();
            if(!restore)
            {
                var backup=new Backup(device,Parameter.Path,original,target);
                Store(backup with{Checksum=backup.Digest()});
            }
            using var socket=new UdpClient(AddressFamily.InterNetwork);
            socket.Connect(peer);
            token.ThrowIfCancellationRequested();
            using var authorized=CancellationTokenSource.CreateLinkedTokenSource(token,permission);
            await SessionSafety.Send(device,socket,packet,authorized.Token);
            await Task.Delay(70,token);
            long beforeRead=revision;
            var actual=await Read(token);
            if(!Matches(actual,target) || (revision!=beforeRead && Value!=actual))
                throw new IOException("Đọc lại không khớp. Kiểm tra bàn trộn và bản lưu.");
            Value=actual;
            CheckFile();
            if(restore){File.Delete(file);Pending=null;}
        }
        catch{Value=null;throw;}
        finally{busy=false;}
    }
    bool Matches(float actual,float target)=>Parameter.Integer || target==0 || actual==0?
        actual==target:Math.Abs(actual-target)<=.0011f;
    public void Dispose(){lifetime.Cancel();lifetime.Dispose();}
}
