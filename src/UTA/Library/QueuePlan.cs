using System.IO.Compression;
using UTA.Player;

namespace UTA.Library;

internal sealed record SeriesTrack(string Language,string Title,bool External,bool Off=false,string Layout="",int Position=-1)
{
    internal static string LanguageKey(string value)=>value.ToLowerInvariant().Split('-')[0] switch
    {
        "ar"=>"ara","en"=>"eng","ja"=>"jpn","ko"=>"kor","fr" or "fre"=>"fra",
        "de" or "ger"=>"deu","es"=>"spa","zh" or "chi"=>"zho","und"=>"",var lang=>lang
    };

    // Track IDs belong to a single file. Never guess between two dubs or subtitle editions.
    internal string? Resolve(IEnumerable<(string Id,SeriesTrack Track)> candidates)
    {
        if(Off)return "no";
        if(Layout!="" && LanguageKey(Language)=="" && Title=="")
            return candidates.FirstOrDefault(x=>x.Track.Layout==Layout && x.Track.Position==Position).Id;
        var same=candidates.Where(x=>x.Track.External==External &&
            LanguageKey(x.Track.Language)==LanguageKey(Language)).ToArray();
        var exact=same.Where(x=>string.Equals(x.Track.Title,Title,StringComparison.OrdinalIgnoreCase)).ToArray();
        if(Title!="" && exact.Length==1)return exact[0].Id;
        return same.Length==1 && (LanguageKey(Language)!="" || External) ? same[0].Id : null;
    }
}

internal sealed record QueuePlan(Catalog Db,Work Work,Matcher Match,Dictionary<string,Asset> Files,int Threshold)
{
    public Picture ResolvePicture(Picture defaults)
    {
        if(Work.PictureSettings is {} saved)return saved.Copy();
        var result=defaults.Copy();
        if(Work.Picture=="Cinema")return result.Select("Cinema");
        if(Picture.Presets.Contains(Work.Picture))result.Preset=Work.Picture;
        return result;
    }
    public void StorePicture(Picture? picture)
    {
        var key=Files.Values.First().Show;
        Db.Batch(()=>{
            var current=Db.For(key);
            current.Picture=picture?.Preset??"";
            current.PictureSettings=picture?.Copy();
            Db.Put(key,current);
        });
        Work.Picture=picture?.Preset??"";
        Work.PictureSettings=picture?.Copy();
    }
    public string SubtitlePriority{get;set;}="ara,ar,eng,en";
    public string AudioPriority{get;set;}="";
    public int Start{get;set;}
    static IEnumerable<(string Id,SeriesTrack Track)> Choices(Mpv m,string key)
    {
        int count=m.Int("track-list/count");
        var tracks=new List<(string Id,SeriesTrack Track,string Format)>();
        for(int i=0;i<count;i++)
        {
            string p=$"track-list/{i}/";
            if(m.Get(p+"type")!=(key=="aid"?"audio":"sub"))continue;
            var track=new SeriesTrack(m.Get(p+"lang"),m.Get(p+"title").Trim(),m.Get(p+"external")=="yes");
            tracks.Add((m.Get(p+"id"),track,m.Get(p+"codec")+"/"+m.Get(p+"demux-channel-count")));
        }
        var layout=string.Join("|",tracks.Select(x=>x.Format+":"+x.Track.Language+":"+x.Track.External+":"+(x.Track.Title!="")));
        for(int i=0;i<tracks.Count;i++)
        {
            var (id,track,_)=tracks[i];
            if(!track.External && track.Title=="" && SeriesTrack.LanguageKey(track.Language)=="")
                track=track with{Layout=layout,Position=i};
            yield return (id,track);
        }
    }
    public void RememberTrack(Mpv m,string path,string key,string value)
    {
        if(!Files.TryGetValue(path,out var a)||a.Name.Episode<=0||a.Name.Part=="Extra")return;
        var choice=value=="no"?new SeriesTrack("","",false,true):Choices(m,key).FirstOrDefault(x=>x.Id==value).Track;
        if(choice!=null)Db.Put(a.Show+"|"+key,choice);
    }
    public void RestoreTracks(Mpv m,string path,TrackSelection file)
    {
        if(!Files.TryGetValue(path,out var a)||a.Name.Episode<=0||a.Name.Part=="Extra")return;
        foreach(var key in new[]{"aid","sid"})
        {
            if(file.Options.ContainsKey(key)||key=="sid" && Work.Links.ContainsKey(path))continue;
            var pref=Db.Get<SeriesTrack>(a.Show+"|"+key);
            if(pref?.Resolve(Choices(m,key)) is {} value)m.Set("file-local-options/"+key,value);
        }
    }
    // Playback writes from the MPV worker while the hidden library retains its last snapshot.
    internal readonly System.Collections.Concurrent.ConcurrentDictionary<string,Viewed> SessionViews=new(StringComparer.OrdinalIgnoreCase);
    public void Save(string path,double seconds,double duration,bool ended)
    {
        if(!Files.ContainsKey(path))return;
        try
        {
            bool complete=ended||duration>0 && seconds>=duration*Threshold/100;
            new ViewingHistory(Db,Path.GetDirectoryName(Db.Folder)!).Log(path,seconds,duration,complete);
            SessionViews[path]=new(seconds,duration,complete||SessionViews.GetValueOrDefault(path)?.Done==true,DateTime.UtcNow);
        }
        catch(Exception e){AppLog.Write(Db.Folder,e.Message);}
    }
    public void Tracks(Mpv m,string path,List<string> temp,TrackSelection selected)
    {
        if(!Files.TryGetValue(path,out var a))return;
        string priority=SubtitlePriority;
        if(a.Name.Episode>0 && a.Name.Part!="Extra" && !selected.Options.ContainsKey("sid") &&
            Db.Get<SeriesTrack>(a.Show+"|sid") is {External:true,Language.Length:>0} remembered)
            priority=SeriesTrack.LanguageKey(remembered.Language)+","+priority;
        var picked=Match.Pick(a,Work,priority);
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
        bool prefer=Work.Links.ContainsKey(path) || picked.Sub.Name.Lang!="" && priority.StartsWith(picked.Sub.Name.Lang,StringComparison.OrdinalIgnoreCase);
        bool embedded=Enumerable.Range(0,Math.Max(0,m.Int("track-list/count"))).Any(i=>m.Get($"track-list/{i}/type")=="sub" &&
            m.Get($"track-list/{i}/lang") is {Length:>0} lang && priority.StartsWith(lang,StringComparison.OrdinalIgnoreCase));
        m.Command("sub-add",file,prefer||!embedded?"select":"auto");
    }
}
