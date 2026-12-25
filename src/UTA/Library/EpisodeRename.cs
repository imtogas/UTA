using System.Text.Json;
using UTA.Player;

namespace UTA.Library;

internal record EpisodeMove(string From,string To,long Stamp,long Size,int Season,int Number);
internal record RenameUndo(EpisodeMove[] Reverse,Revision?[] Revisions,MediaName?[] Originals);
internal static class EpisodeRename
{
    static readonly StringComparer Ignore=StringComparer.OrdinalIgnoreCase;
    internal static bool Regular(Asset a)=>a.Name.Episode>0&&a.Name.End==a.Name.Episode&&a.Name.Part==""&&a.Name.Season!=0;

    internal static List<Asset[]> Slots(Asset[] title,int? season)
    {
        var groups=title.Where(a=>Regular(a)&&(season==null||a.Name.Season==season))
            .GroupBy(a=>(a.Name.Season,a.Name.Episode)).ToArray();
        // A single numbered season may be split between S01E01 and absolute filenames.
        // Across distinct seasons keep repeated episode numbers in separate slots.
        bool multiple=groups.Select(g=>g.Key.Season).Where(n=>n>0).Distinct().Skip(1).Any();
        return groups.OrderBy(g=>multiple?g.Key.Season:0).ThenBy(g=>g.Key.Episode)
            .ThenBy(g=>g.Key.Season).Select(g=>g.ToArray()).ToList();
    }

    internal static EpisodeMove[] Plan(IEnumerable<Asset[]> slots,int first,int season,bool code)
    {
        var result=new List<EpisodeMove>();
        foreach(var slot in slots){
            if(first is <1 or >99999||season is 0 or <-1 or >999||code&&season<1)throw new ArgumentException("Invalid episode or season.");
            int version=0;
            foreach(var file in slot){
                if(!Regular(file))throw new ArgumentException("Only single episodes are supported.");
                string title=string.Concat(file.Name.Title.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?' ':c)).Trim(' ','.');
                string suffix=code?$"S{season:00}E{first:00}":(season>0?$"Season {season} ":"")+$"Episode {first}";
                if(slot.Length>1)suffix+=$" [{file.Quality} v{++version}]";
                string target=Path.Combine(Path.GetDirectoryName(file.Path)!,title+" - "+suffix+Path.GetExtension(file.Path));
                result.Add(new(file.Path,target,file.Stamp,file.Size,season,first));
            }
            first++;
        }
        return result.ToArray();
    }

    internal static void Validate(EpisodeMove[] moves)
    {
        var sources=moves.Select(x=>x.From).ToHashSet(Ignore);
        if(moves.Length==0||sources.Count!=moves.Length||moves.Select(x=>x.To).Distinct(Ignore).Count()!=moves.Length)
            throw new IOException("Duplicate names. Check episode versions.");
        foreach(var m in moves){
            var info=new FileInfo(m.From);
            if(!LocalFiles.Video.Contains(info.Extension,Ignore)||!info.Exists||info.LastWriteTimeUtc.Ticks!=m.Stamp||info.Length!=m.Size||info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Missing or changed file: "+info.Name);
            if(!Ignore.Equals(info.DirectoryName,Path.GetDirectoryName(Path.GetFullPath(m.To)))||
                !Ignore.Equals(info.Extension,Path.GetExtension(m.To))||Path.GetFileName(m.To).Length>255||
                Directory.Exists(m.To)||!sources.Contains(m.To)&&File.Exists(m.To))
                throw new IOException("Name conflict: "+Path.GetFileName(m.To));
        }
    }

    // Stage in the same directory so swaps and case-only changes never overwrite another file.
    internal static void Apply(Catalog db,string key,EpisodeMove[] moves,bool undo=false)
    {
        var previous=undo?db.Get<RenameUndo>(key)??throw new IOException("Nothing to undo."):null;
        if(previous!=null)moves=previous.Reverse;
        Validate(moves);
        var map=moves.ToDictionary(m=>m.From,m=>m.To,Ignore);
        var destinations=map.Values.ToHashSet(Ignore);
        bool Collision(string path)=>!map.ContainsKey(path)&&destinations.Contains(path);
        string Next(string path)=>map.GetValueOrDefault(path,path);
        var known=db.Recognized().Where(a=>a.Show==key).ToDictionary(a=>a.Path,Ignore);
        if(moves.Any(x=>!known.ContainsKey(x.From)))throw new IOException("Library changed. Reopen this title.");
        var player=Path.GetDirectoryName(db.Folder)!;
        string progress=Path.Combine(player,"progress.json"),tracks=Path.Combine(player,"tracks.json");
        List<T> Load<T>(string path)=>File.Exists(path)?JsonSerializer.Deserialize<List<T>>(File.ReadAllBytes(path))??throw new IOException(path):[];
        var marks=Load<Mark>(progress);
        var selections=Load<TrackSelection>(tracks);
        if(marks.Any(x=>Collision(x.Path))||selections.Any(x=>Collision(x.Path)))throw new IOException("Destination has playback data.");
        string tmp=Guid.NewGuid().ToString("N");
        var stage=moves.Select((m,i)=>Path.Combine(Path.GetDirectoryName(m.From)!,$".uta-{tmp}-{i}.tmp")).ToArray();
        var journal=Path.Combine(db.Folder,"rename-pending.json");
        if(File.Exists(journal))throw new IOException("Unfinished rename. Check "+journal);
        var rollback=new Stack<Action>();
        bool ownsLog=false;
        try{
            using(var log=new FileStream(journal,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                ownsLog=true;
                JsonSerializer.Serialize(log,new{moves,stage});log.Flush(true);
            }
            db.Batch(()=>{
                var work=db.For(key);
                var originals=moves.Select(m=>db.Get<Asset>(m.From)??throw new IOException(m.From)).ToArray();
                var edits=moves.Select(m=>db.Get<Revision>(m.From)).ToArray();
                var views=moves.Select(m=>db.Get<Viewed>(m.From)).ToArray();
                var history=moves.Select(m=>db.Get<WatchEvent>(m.From)).ToArray();
                foreach(var m in moves){
                    if(Collision(m.To)&&(db.Get<Asset>(m.To)!=null||db.Get<Revision>(m.To)!=null||db.Get<Viewed>(m.To)!=null||db.Get<WatchEvent>(m.To)!=null||work.Links.ContainsKey(m.To)))
                        throw new IOException("Destination has library data: "+Path.GetFileName(m.To));
                }
                foreach(var m in moves){
                    db.Remove<Asset>(m.From);db.Remove<Revision>(m.From);db.Remove<Viewed>(m.From);db.Remove<WatchEvent>(m.From);
                }
                var reverse=new List<EpisodeMove>();
                for(int i=0;i<moves.Length;i++){
                    var m=moves[i];var file=known[m.From];var a=originals[i];
                    reverse.Add(new(m.To,m.From,m.Stamp,m.Size,file.Name.Season,file.Name.Episode));
                    var revision=previous!=null?previous.Revisions[i]:(edits[i]??new Revision()) with{
                        Target=key,Kind=file.Kind,Title=file.Name.Title,Season=m.Season,Episode=m.Number,Part=""};
                    db.Put(m.To,a with{Path=m.To,SubtitleName=previous!=null?previous.Originals[i]:a.SubtitleName??file.Name});
                    if(revision!=null)db.Put(m.To,revision);
                    if(views[i] is {} view)db.Put(m.To,view);
                    if(history[i] is {} entry)db.Put(m.To,entry);
                }
                work.Links=work.Links.ToDictionary(x=>Next(x.Key),x=>x.Value);
                db.Put(key,work);
                if(undo)db.Remove<RenameUndo>(key);
                else db.Put(key,new RenameUndo(reverse.ToArray(),edits,originals.Select(a=>a.SubtitleName).ToArray()));
                void Move(string from,string to){
                    File.Move(from,to);
                    rollback.Push(()=>File.Move(to,from));
                }
                for(int i=0;i<moves.Length;i++)Move(moves[i].From,stage[i]);
                for(int i=0;i<moves.Length;i++)Move(stage[i],moves[i].To);
                if(marks.Any(x=>map.ContainsKey(x.Path))){
                    LocalFiles.Write(progress,marks.Select(x=>x with{Path=Next(x.Path)}));
                    rollback.Push(()=>LocalFiles.Write(progress,marks));
                }
                if(selections.Any(x=>map.ContainsKey(x.Path))){
                    LocalFiles.Write(tracks,selections.Select(x=>x with{Path=Next(x.Path)}));
                    rollback.Push(()=>LocalFiles.Write(tracks,selections));
                }
            });
        }catch{
            bool failed=false;
            while(rollback.TryPop(out var restore))try{restore();}catch{failed=true;}
            if(failed)throw new IOException("Recovery required. Keep "+journal);
            if(ownsLog)File.Delete(journal);
            throw;
        }
        File.Delete(journal);
    }
}
