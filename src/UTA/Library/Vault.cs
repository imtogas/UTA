using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace UTA.Library;

internal static class Vault
{
    static bool Inside(string file,string folder)=>Path.GetFullPath(file).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))+"\\",StringComparison.OrdinalIgnoreCase);
    public static string Identity(string path)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())))[..24];
    static void CheckTree(string path)
    {
        for(var d=new DirectoryInfo(path);d!=null;d=d.Parent)
            if(d.LinkTarget!=null || d.Exists && d.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new IOException("Linked folders are excluded");
    }
    public static string Destination(string root,string relative)
    {
        CheckTree(root);
        if(!Directory.Exists(root)||Path.IsPathRooted(relative)||relative.Contains(':')||relative.Split('/','\\').Any(s=>s is "" or "." or ".."||s.EndsWith('.')||s.EndsWith(' ')))throw new InvalidDataException("Invalid archive path");
        string file=Path.GetFullPath(Path.Combine(root,relative));
        if(!Inside(file,root))throw new InvalidDataException();
        CheckTree(Path.GetDirectoryName(file)!);
        var f=new FileInfo(file);
        if(f.LinkTarget!=null||f.Exists&&f.Attributes.HasFlag(FileAttributes.ReparsePoint))throw new InvalidDataException();
        return file;
    }
    public static string NewName(string target,string prefix="save")
    {
        Directory.CreateDirectory(target);
        return Path.Combine(target,$"{prefix}-{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid().ToString("N")[..6]}.zip");
    }
    static void Atomic(ZipArchiveEntry entry,string file)
    {
        var tmp=file+"."+Guid.NewGuid()+".tmp";
        try{
            using(var input=entry.Open())
            using(var output=new FileStream(tmp,FileMode.CreateNew))
            {
                byte[] buffer=new byte[65536];int read;
                while((read=input.Read(buffer))!=0){if(output.Length+read>entry.Length)throw new InvalidDataException();output.Write(buffer,0,read);}
                if(output.Length!=entry.Length)throw new InvalidDataException();
            }
            File.Move(tmp,file,true);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    static readonly string[] configs=["settings.json","Player/preferences.json","Player/progress.json","Player/tracks.json","Player/input.conf","Player/mpv.conf","Player/Catalog/media.db"];
    public static void Export(Catalog db,string root,string path)
    {
        var snapshot=Path.Combine(db.Folder,Guid.NewGuid()+".db");
        try{
            db.Backup(snapshot);
            using var z=ZipFile.Open(path,ZipArchiveMode.Create);
            foreach(string name in configs)
            {
                string file=name.EndsWith(".db")?snapshot:Destination(root,name);
                if(File.Exists(file))z.CreateEntryFromFile(file,name,CompressionLevel.Fastest);
            }
        }finally{if(File.Exists(snapshot))File.Delete(snapshot);}
    }
    // Run only on explicit local confirmation at startup before opening the catalog.
    public static void Import(string root,string zip)
    {
        using var z=ZipFile.OpenRead(zip);
        var plan=z.Entries.Select(x=>(File:Destination(root,x.FullName),Entry:x)).ToList();
        if(plan.Any(x=>!configs.Contains(x.Entry.FullName)||x.Entry.Length>512*1024*1024) || !plan.Any(x=>x.Entry.FullName.EndsWith(".db")))throw new InvalidDataException();
        foreach(var (_,x) in plan)
        {
            using var input=x.Open();
            if(x.Name.EndsWith(".json")){using var doc=JsonDocument.Parse(input);}
            if(x.Name.EndsWith(".db")){byte[] header=new byte[16];input.ReadExactly(header);if(Encoding.ASCII.GetString(header)!="SQLite format 3\0")throw new InvalidDataException();}
        }
        var dbFile=Destination(root,"Player/Catalog/media.db");
        using(var db=new Catalog(Path.Combine(root,"Player")))Export(db,root,NewName(Path.Combine(root,"Backups"),"before-uta"));
        if(File.Exists(dbFile+"-wal")||File.Exists(dbFile+"-shm"))throw new IOException("Close other windows using this profile.");
        foreach(var (file,entry) in plan){Directory.CreateDirectory(Path.GetDirectoryName(file)!);Atomic(entry,file);}
    }
}
