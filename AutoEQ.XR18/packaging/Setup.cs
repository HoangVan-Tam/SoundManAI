using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;
using System.Security.Cryptography;
using System.Runtime.InteropServices;

[assembly: AssemblyVersion("0.83.0.0")]
[assembly: AssemblyProduct("SoundMan AI")]
static class Setup
{
    [STAThread]
    static int Main(string[] args)
    {
        bool verify=args.Length==1 && args[0]=="--verify";
        try
        {
            if(args.Length!=0 && !verify)return 2;
            var version=Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
            string root=verify?Path.Combine(Path.GetTempPath(),"SoundMan-verify-"+Guid.NewGuid().ToString("N")):
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","SoundMan AI");
            string target=Path.Combine(root,version);
            if(!verify && MessageBox.Show("Cài đặt hoặc cập nhật SoundMan AI "+version+" vào\n"+target+
                "\n\nBản trước và hồ sơ cá nhân được giữ nguyên.","SoundMan AI",MessageBoxButtons.OKCancel)!=DialogResult.OK)return 0;
            Directory.CreateDirectory(root);
            var stage=Directory.CreateDirectory(Path.Combine(root,"stage-"+Guid.NewGuid().ToString("N")));
            try
            {
                using(var data=Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
                using(var zip=new ZipArchive(data,ZipArchiveMode.Read))
                {
                    foreach(var item in zip.Entries)
                    {
                        var dest=Path.GetFullPath(Path.Combine(stage.FullName,item.FullName));
                        if(!dest.StartsWith(stage.FullName+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException();
                        Directory.CreateDirectory(Path.GetDirectoryName(dest));
                        if(item.Name.Length>0)item.ExtractToFile(dest);
                    }
                }
                string[] manifest=File.ReadAllLines(Path.Combine(stage.FullName,"manifest.sha256"));
                Validate(stage.FullName,manifest);
                if(verify)return 0;
                if(Directory.Exists(target))Validate(target,manifest);
                else Directory.Move(stage.FullName,target);
                dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic shortcut=shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"SoundMan AI.lnk"));
                shortcut.TargetPath=Path.Combine(target,"AutoEQ.App.exe");
                shortcut.WorkingDirectory=target;
                shortcut.Save();
                Marshal.FinalReleaseComObject(shortcut);
                Marshal.FinalReleaseComObject(shell);
                MessageBox.Show("Đã cài đặt. Mở SoundMan AI từ menu Start.","SoundMan AI");
                return 0;
            }
            finally
            {
                if(Directory.Exists(stage.FullName))Directory.Delete(stage.FullName,true);
                if(verify)Directory.Delete(root);
            }
        }
        catch(Exception ex)
        {
            if(verify)Console.Error.WriteLine(ex);
            else MessageBox.Show(ex.Message,"Không thể cài SoundMan AI");
            return 1;
        }
    }

    static void Validate(string folder,string[] manifest)
    {
        if(!File.Exists(Path.Combine(folder,"AutoEQ.App.exe")) || manifest.Length==0)throw new InvalidDataException();
        using(var sha=SHA256.Create())
        foreach(string row in manifest)
        {
            using(var f=File.OpenRead(Path.Combine(folder,row.Substring(66))))
                if(BitConverter.ToString(sha.ComputeHash(f)).Replace("-","")!=row.Substring(0,64))
                    throw new InvalidDataException("Sai mã kiểm tra "+row.Substring(66));
        }
    }
}
