using System;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("UTA Setup")]
[assembly: AssemblyProduct("UTA Dev Beta")]
[assembly: AssemblyVersion("1.7.0.4")]

internal static class Setup
{
    const string Title="UTA Dev Beta";
    static string Under(string parent,string name)
    {
        string root=Path.GetFullPath(parent).TrimEnd('\\')+"\\";
        string full=Path.GetFullPath(Path.Combine(root,name));
        if(!full.StartsWith(root,StringComparison.OrdinalIgnoreCase)||name.Contains(":")||Path.IsPathRooted(name))throw new InvalidDataException(name);
        for(var dir=new DirectoryInfo(Path.GetDirectoryName(full));dir!=null;dir=dir.Parent)
            if(dir.Exists && (dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked install path");
        return full;
    }
    static string Hash(Stream s){using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(s)).Replace("-","");}
    static void CheckOrExtract(Stream payload,string folder)
    {
        if(!String.Equals(Hash(payload),Release.Digest,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Checksum error");
        payload.Position=0;
        using(var zip=new ZipArchive(payload,ZipArchiveMode.Read,true))
        {
            if(zip.GetEntry("UTA.exe")==null||zip.GetEntry("libmpv-2.dll")==null||zip.GetEntry("LICENSE")==null)throw new InvalidDataException();
            foreach(var x in zip.Entries)
            {
                if(x.Name=="")continue;
                string file=Under(folder??Path.GetTempPath(),x.FullName);
                if(folder==null)continue;
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                using(var input=x.Open())
                using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write))
                {
                    input.CopyTo(output);
                    if(output.Length!=x.Length)throw new InvalidDataException();
                }
            }
        }
    }
    static void Shortcut(string path,string name)
    {
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        string link=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),name+".lnk");
        dynamic shortcut=shell.CreateShortcut(link);
        shortcut.TargetPath=Path.Combine(path,"UTA.exe");
        shortcut.WorkingDirectory=path;shortcut.IconLocation=shortcut.TargetPath+",0";shortcut.Save();
    }
    static bool HasRuntime()
    {
        using(var key=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64"))
            return key!=null && Convert.ToInt32(key.GetValue("Installed"))==1 && Convert.ToInt32(key.GetValue("Minor"))>=50;
    }
    [STAThread] static int Main(string[] args)
    {
        bool verify=args.Length==1 && args[0]=="--verify";
        try
        {
            using(var payload=Assembly.GetExecutingAssembly().GetManifestResourceStream("Portable"))
            {
                if(verify){CheckOrExtract(payload,null);return 0;}
                string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs",Title);
                string dir=Under(root,Release.Version+"-"+Release.Digest.Substring(0,8));
                if(MessageBox.Show("تثبيت إصدار UTA Dev التجريبي لهذا الحساب؟ سيضاف اختصار مستقل إلى قائمة ابدأ.\nInstall "+Release.Version+" for this user with a separate Start menu shortcut?\n\n"+dir,Title,MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return 0;
                string marker=Under(dir,"installed.sha256");
                if(!File.Exists(marker)||File.ReadAllText(marker)!=Release.Digest)
                {
                    if(Directory.Exists(dir))dir=Under(root,Release.Version+"-"+Guid.NewGuid().ToString("N"));
                    CheckOrExtract(payload,dir);
                    File.WriteAllText(Under(dir,"installed.sha256"),Release.Digest);
                }
                if(!HasRuntime() && MessageBox.Show("يلزم Microsoft Visual C++ x64 للتصوير. فتح المثبّت الرسمي؟\nOpen Microsoft Visual C++ x64 setup?",Title,MessageBoxButtons.YesNo)==DialogResult.Yes)
                    using(var p=Process.Start(new ProcessStartInfo(Under(dir,"Runtime/vc_redist.x64.exe")){UseShellExecute=true}))p.WaitForExit();
                string state=Under(root,"active.txt");
                if(File.Exists(state))
                {
                    string previous=File.ReadAllText(state);
                    if(previous!=Path.GetFileName(dir) && previous==Path.GetFileName(previous) && File.Exists(Under(root,previous+"\\UTA.exe")))
                        Shortcut(Under(root,previous),Title+" - Previous");
                }
                Shortcut(dir,Title);
                File.WriteAllText(state,Path.GetFileName(dir));
                MessageBox.Show("جاهز من قائمة ابدأ · Ready in Start\n"+dir,Title);
            }
            return 0;
        }catch(Exception ex){if(!verify)MessageBox.Show(ex.Message,Title);return 1;}
    }
}
