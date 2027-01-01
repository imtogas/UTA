using System.Text.RegularExpressions;
namespace UTA.Library;

// A virtual catalog view. Keep source rows, watched positions and old corrections addressable by their original keys.
internal sealed record Revision(string? Target=null,string? Kind=null,int? Season=null,int? Episode=null,string? Part=null,bool Hidden=false,string? Title=null);
internal sealed class Recognition(Catalog db)
{
    readonly System.Collections.Concurrent.ConcurrentDictionary<string,(long,MediaName)> parsed=new(StringComparer.OrdinalIgnoreCase);
    static bool Has(string text,string pattern)=>Regex.IsMatch(text,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    MediaName Name(Asset a)
    {
        if(parsed.TryGetValue(a.Path,out var cached)&&cached.Item1==a.Stamp)return cached.Item2;
        if(a.SubtitleName!=null)return a.SubtitleName;
        var n=MediaName.Parse(a.Path.Split('|').Last(),a.Kind=="subs"?"subs":"anime");
        if(a.Kind=="subs" && n.Lang=="")n=n with{Lang=a.Name.Lang};
        parsed[a.Path]=(a.Stamp,n);
        return n;
    }
    public Asset[] Read()
    {
        var roots=db.Options.Roots.ToDictionary(x=>x.Path,StringComparer.OrdinalIgnoreCase);
        var edits=db.All<Revision>();
        var old=db.All<Work>();
        var list=new List<(Asset File,string Legacy)>();
        foreach(var a in db.All<Asset>().Values)
        {
            if(!roots.TryGetValue(a.Root,out var root) || edits.GetValueOrDefault(a.Path)?.Hidden==true)continue;
            try{
                var n=Name(a);
                string kind=root.Kind;
                var file=Path.GetFileNameWithoutExtension(a.Path);
                if(a.Kind!="subs" && n.Year>0 && n.Season<0 && n.Part=="" && n.Episode>0
                    && !Has(file,@"\b(?:ep?|episode)\s*\d+| - \d{1,3}\b"))
                    n=MediaName.Parse(a.Path,"movies");
                if(a.Kind=="subs")kind="subs";
                else if(Has(file,@"^(?:video\d{8,}|desktop[._ -]\d{4}|VID[_-]\d+|IMG[_-]\d+|recording[_ -]\d+|screen recording|[0-9a-f]{20,})"))kind="local";
                else
                {
                    // Root labels are hints. A mixed directory can contain a live-action series,
                    // a film and tagged animation, with no relation to its own name.
                    bool fansub=Has(file,@"^\[[^\]]{2,40}\]\s*") && !Has(file,@"^\[(?:\d{3,4}p|4K|19\d\d|20\d\d|WEB|BluRay)");
                    bool japanese=Has(a.Embedded+" "+a.Audio+" "+file,@"\b(jpn|japanese)\b|[\u3040-\u30ff]");
                    bool anime=n.Part is "OVA" or "ONA" or "OAD" || fansub && (n.Episode>0 || n.Quality!="" || japanese)
                        || japanese && (kind=="anime" || n.Season<0 && n.Episode>0);
                    if(n.Part=="Extra")kind="unmatched";
                    else if(anime)kind="anime";
                    else if(n.Episode>0)kind=kind=="anime" && n.Season<0?"anime":"series";
                    else if(n.Year>0 || kind=="movies")kind="movies";
                    else if(kind=="anime" && n.Quality!="")kind="anime";
                    else if(kind!="local")kind="unmatched";
                }
                if(kind=="movies" && n.Episode>0 && n.Season<0 && n.Part=="")n=MediaName.Parse(a.Path,"movies");
                list.Add((a with{Name=n,Kind=kind},a.Show));
            }catch(Exception e){Player.AppLog.Write(db.Folder,e.Message);list.Add((a,a.Show));}
        }
        var groups=list.Where(x=>x.File.Kind!="subs"&&x.File.Name.Part!="Extra").ToLookup(x=>x.File.Name.Key,x=>x.File);
        var folders=list.Where(x=>x.File.Kind!="subs"&&x.File.Name.Part!="Extra").ToLookup(x=>Path.GetDirectoryName(x.File.Path),x=>x.File);
        var result=new List<Asset>();
        var inherit=new Dictionary<string,HashSet<string>>();
        // Share only the peer vote within this snapshot. Per-file overrides and pins still run below.
        var votes=new Dictionary<(string Title,bool Film,int Year),(int Year,string? Kind)>();
        foreach(var (f,legacy) in list)
        {
            if(f.Kind=="subs"){result.Add(f);continue;}
            var n=f.Name;
            var bucket=(Title:n.Key,Film:n.Episode==0,n.Year);
            string kind=f.Kind;
            Asset[] candidates=[];
            if(n.Part!="Extra" && votes.TryGetValue(bucket,out var vote))
            {
                if(n.Year!=vote.Year)n=n with{Year=vote.Year};
                kind=vote.Kind??kind;
            }
            else
            {
                candidates=groups[bucket.Title].Where(x=>n.Part=="Extra" || (x.Name.Episode==0)==bucket.Film).ToArray();
                if(n.Part=="Extra" && candidates.Length==0)
                {
                    var dir=new DirectoryInfo(Path.GetDirectoryName(f.Path)!);
                    if(Has(dir.Name,@"^(extras?|trailers?|bonus)$"))dir=dir.Parent!;
                    if(dir!=null && !dir.FullName.Equals(f.Root,StringComparison.OrdinalIgnoreCase))
                        candidates=folders[dir.FullName].ToArray();
                }
                string? winner=null;
                if(candidates.Length>0 && (n.Part!="Extra" || candidates.Select(x=>x.Name.Key).Distinct().Count()==1))
                {
                    var years=candidates.Select(x=>x.Name.Year).Where(x=>x!=0).Distinct().ToArray();
                    if(n.Year==0 && years.Length==1)n=n with{Year=years[0]};
                    var peers=candidates.Where(x=>x.Name.Year==0 || x.Name.Year==n.Year).ToArray();
                    if(peers.Length>0 && (years.Length<=1||n.Year!=0))
                    {
                        kind=winner=peers.GroupBy(x=>x.Kind).OrderByDescending(g=>g.Count()).First().Key;
                        if(n.Part=="Extra")n=n with{Title=peers[0].Name.Title};
                    }
                }
                if(n.Part!="Extra")votes[bucket]=(n.Year,winner);
            }
            var item=f with{Kind=kind,Name=n};
            string key=item.Show;
            if(n.Part=="Extra")
            {
                var options=candidates.Where(x=>n.Year==0||x.Name.Year==0||x.Name.Year==n.Year).Select(x=>x with{Kind=kind,Name=x.Name with{Year=n.Year}}).Select(x=>x.Show).Distinct().ToArray();
                if(options.Length==1)key=options[0];else{kind="unmatched";key="unmatched|"+n.Key;}
            }
            if(kind is "local" or "unmatched" && n.Part!="Extra")key=kind+"|"+f.Path;
            // Keep classification separate from the persistent identity used by playback and subtitles.
            var known=old.GetValueOrDefault(key)??old.GetValueOrDefault(legacy);
            if(kind is not ("local" or "unmatched") && known?.Pinned is {} match)
                kind=match.Provider switch{
                    "Kitsu"=>"anime",
                    "TVmaze" or "tv" when kind!="anime"=>"series",
                    "movie" when kind!="anime"=>"movies",
                    _=>kind
                };
            if(edits.TryGetValue(f.Path,out var rev))
            {
                key=rev.Target??key;kind=rev.Kind??kind;
                n=n with{Season=rev.Season??n.Season,Episode=rev.Episode??n.Episode,End=rev.Episode??n.End,Part=rev.Part??n.Part,Title=rev.Title??n.Title};
            }
            result.Add(item with{Kind=kind,Name=n,Identity=key});
            if(!inherit.TryGetValue(key,out var from))inherit[key]=from=[];
            from.Add(legacy);
            // Auto roots used a series key at scan time and an anime key in the UI.
            // Part-aware reparsing must retain the settings attached to that prior UI key.
            int separator=legacy.IndexOf('|');
            if(separator>=0 && kind=="anime" && legacy.StartsWith("series|") && n.Episode>0)
                from.Add("anime"+legacy[separator..]);
        }
        var tracks=db.All<SeriesTrack>();
        foreach(var (key,sources) in inherit)
        {
            var source=sources.Where(old.ContainsKey).Where(k=>k!=key).Select(k=>old[k]).ToArray();
            if(source.Length==0&&!sources.Any(k=>k!=key&&(tracks.ContainsKey(k+"|aid")||tracks.ContainsKey(k+"|sid"))))continue;
            if(db.Get<Migration>(key)!=null)continue;
            db.BeforeRegrouping();
            var target=db.Get<Work>(key)??source.OrderByDescending(w=>w.Data!=null).FirstOrDefault()??new Work();
            foreach(var w in source)Merge(target,w);
            if(target.Pinned==null&&target.Data==null){target.Checked=default;target.RetryAt=default;target.Failures=0;target.Candidates=[];}
            db.Put(key,target);db.Put(key,new Migration(true));
            foreach(var suffix in new[]{"|aid","|sid"})
                if(!tracks.ContainsKey(key+suffix) && sources.Select(k=>tracks.GetValueOrDefault(k+suffix)).FirstOrDefault(t=>t!=null) is {} choice)
                    db.Put(key+suffix,choice);
        }
        return result.ToArray();
    }
    public static void Merge(Work to,Work from)
    {
        if(ReferenceEquals(to,from))return;
        to.Favorite|=from.Favorite;
        to.Later|=from.Later;
        to.Aliases=to.Aliases.Concat(from.Aliases).Append(from.Title).Where(t=>t!="").Distinct().ToList();
        foreach(var kv in from.Links)to.Links.TryAdd(kv.Key,kv.Value);
        foreach(var kv in from.Offset)to.Offset.TryAdd(kv.Key,kv.Value);
        if(to.Audio=="")to.Audio=from.Audio;
        if(to.Sub=="ara,ar,eng,en")to.Sub=from.Sub;
        if(to.Picture==""){to.Picture=from.Picture;to.PictureSettings=from.PictureSettings?.Copy();}
        if(to.Intro==0)to.Intro=from.Intro;
        if(to.Ending==0)to.Ending=from.Ending;
        if(to.Poster==""&&to.PosterUrl==""){to.Poster=from.Poster;to.PosterUrl=from.PosterUrl;}
        if(to.Data==null){to.Data=from.Data;to.Pinned=from.Pinned;}
    }
    sealed record Migration(bool Done);
}
