using System.Text.Json;
using AutoEQ.XR18;

namespace AutoEQ.Calibration;

public sealed partial class ProfileStore
{
    // Transfer logical profiles, not a live SQLite file, device recovery journals or audio.
    static readonly string[] Branches=["Soundcheck","Shows","Expert","Stages"];
    static IEnumerable<string> Files(string root)
    {
        foreach(var branch in Branches)
        {
            string dir=Path.Combine(root,branch);
            if(!Directory.Exists(dir))continue;
            if(new DirectoryInfo(dir).LinkTarget!=null)throw new IOException("Thư mục liên kết không được hỗ trợ.");
            var options=new EnumerationOptions{RecurseSubdirectories=true,MaxRecursionDepth=3,
                AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false};
            foreach(var file in Directory.EnumerateFiles(dir,"*.json",options))
                yield return Path.GetRelativePath(root,file);
        }
    }
    public string Snapshot(string root,string destination)
    {
        var name=$"SoundMan-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}";
        var dir=Path.Combine(destination,name);
        Directory.CreateDirectory(Path.Combine(dir,"Calibration"));
        foreach(var item in List())
        {
            var file=Path.Combine(dir,"Calibration",item.Id+".json");
            File.WriteAllBytes(file,JsonSerializer.SerializeToUtf8Bytes(Load(item.Id),Json));
        }
        foreach(var rel in Files(root))
        {
            var path=Path.Combine(dir,rel);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(Path.Combine(root,rel),path);
        }
        File.WriteAllText(Path.Combine(dir,"SoundMan.version"),"1");
        return dir;
    }
    public (int Added,int Conflicts) Exchange(string root,string shared)
    {
        string exchange=Path.Combine(shared,"SoundMan-Sync");
        Directory.CreateDirectory(exchange);
        int added=0;
        var conflicts=0;
        foreach(var snapshot in Directory.GetDirectories(exchange,"SoundMan-*").OrderDescending())
        {
            if(!File.Exists(Path.Combine(snapshot,"SoundMan.version")))continue;
            var result=Merge(root,snapshot);
            added+=result.Added;conflicts+=result.Conflicts;
        }
        Snapshot(root,exchange);
        return (added,conflicts);
    }
    public (int Added,int Conflicts) Merge(string root,string source)
    {
        if(File.ReadAllText(Path.Combine(source,"SoundMan.version"))!="1")throw new InvalidDataException("Sai phiên bản sao lưu.");
        var profiles=new List<Profile>();
        var dir=Path.Combine(source,"Calibration");
        if(new DirectoryInfo(dir).LinkTarget!=null)throw new IOException("Không nhận liên kết.");
        foreach(var file in Directory.EnumerateFiles(dir,"*.json"))
        {
            if(new FileInfo(file).LinkTarget!=null)throw new IOException("Không nhận liên kết.");
            var profile=JsonSerializer.Deserialize<Profile>(File.ReadAllBytes(file),Json);
            if(profile==null || profile.Id+".json"!=Path.GetFileName(file) || !profile.Complete || profile.Applied.Count<2)
            {
                if(profile is {Complete:false} && profile.Id+".json"==Path.GetFileName(file))continue;
                throw new InvalidDataException("Hồ sơ hiệu chuẩn không hợp lệ.");
            }
            profile.Setup.Validate();
            profiles.Add(profile);
        }
        var paths=Files(source).ToArray();
        foreach(var rel in paths)
        {
            string path=Path.Combine(source,rel);
            using var json=JsonDocument.Parse(File.ReadAllBytes(path));
            if(rel.StartsWith("Shows"+Path.DirectorySeparatorChar))ShowPlan.Load(path);
            if(rel.StartsWith("Expert"+Path.DirectorySeparatorChar))ExpertMix.Load(path);
            for(var parent=new FileInfo(Path.Combine(root,rel)).Directory;parent!=null && parent.FullName!=Path.GetFullPath(root);parent=parent.Parent)
                if(parent.LinkTarget!=null)throw new IOException("Không ghi qua liên kết.");
        }
        int added=0,conflicts=0;
        var ids=List().Select(p=>p.Id).ToHashSet();
        foreach(var p in profiles)
        {
            if(ids.Contains(p.Id)){if(Load(p.Id).Created!=p.Created)conflicts++;continue;}
            p.Revision=0;Save(p);added++;
        }
        foreach(var rel in paths)
        {
            var src=Path.Combine(source,rel);var dest=Path.Combine(root,rel);
            if(File.Exists(dest))
            {
                if(!File.ReadAllBytes(dest).AsSpan().SequenceEqual(File.ReadAllBytes(src)))conflicts++;
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(src,dest);added++;
        }
        return (added,conflicts);
    }
}
