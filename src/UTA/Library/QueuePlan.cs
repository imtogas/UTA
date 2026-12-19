using System.IO.Compression;
using UTA.Player;

namespace UTA.Library;

internal sealed record QueuePlan(Catalog Db,Work Work,Matcher Match,Dictionary<string,Asset> Files,int Threshold)
{
    public string SubtitlePriority{get;set;}="ara,ar,eng,en";
    public string AudioPriority{get;set;}="";
    public int Start{get;set;}
    public void Save(string path,double seconds,double duration,bool ended)
    {
        if(!Files.ContainsKey(path))return;
        try{new ViewingHistory(Db,Path.GetDirectoryName(Db.Folder)!).Log(path,seconds,duration,ended||duration>0 && seconds>=duration*Threshold/100);}
        catch(Exception e){AppLog.Write(Db.Folder,e.Message);}
    }
    public void Tracks(Mpv m,string path,List<string> temp,TrackSelection selected)
    {
        if(!Files.TryGetValue(path,out var a))return;
        var picked=Match.Pick(a,Work,SubtitlePriority);
        if(picked==null || !File.Exists(picked.Sub.Path.Split('|')[0]))return;
        string file=picked.Sub.Path;
        var parts=file.Split('|',2);
        if(parts.Length==2)
        {
            using var z=ZipFile.OpenRead(parts[0]);
            if(z.GetEntry(parts[1]) is not {Length: >0 and <=8388608} e)return;
            string ext=Path.GetExtension(e.Name).ToLowerInvariant();
            if(ext is not (".ass" or ".ssa" or ".srt" or ".vtt"))return;
            file=Path.Combine(Db.Folder,Guid.NewGuid().ToString("N")+ext);
            temp.Add(file);
            using var input=e.Open();
            using var output=File.Open(file,FileMode.CreateNew,FileAccess.Write);
            byte[] buffer=new byte[32768];
            int n;
            while((n=input.Read(buffer))>0){if(output.Length+n>8388608)throw new IOException("ZIP limit");output.Write(buffer,0,n);}
        }
        if(selected.External.Contains(file))return;
        bool prefer=Work.Links.ContainsKey(path) || picked.Sub.Name.Lang!="" && SubtitlePriority.StartsWith(picked.Sub.Name.Lang,StringComparison.OrdinalIgnoreCase);
        bool embedded=Enumerable.Range(0,Math.Max(0,m.Int("track-list/count"))).Any(i=>m.Get($"track-list/{i}/type")=="sub" &&
            m.Get($"track-list/{i}/lang") is {Length:>0} lang && SubtitlePriority.StartsWith(lang,StringComparison.OrdinalIgnoreCase));
        m.Command("sub-add",file,prefer||!embedded?"select":"auto");
    }
}
