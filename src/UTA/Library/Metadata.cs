using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Text;
using UTA.Player;

namespace UTA.Library;

internal sealed record Episode(int Season,int Number,string Title,int Minutes,string Still,string Summary)
{
    public DateOnly? AirDate {get;init;}
}
internal sealed record Meta(string Title,string Original,string Description,string Year,string Rating,string Genres,string Status,int Minutes,int Seasons,int Total,string Poster,string Backdrop,string Url,string[] Names,List<Episode> Episodes)
{
    public string CollectionId {get;init;}="";
    public string CollectionName {get;init;}="";
    public string[] Posters {get;init;}=[];
    public Episode? Scheduled {get;init;}
    public Episode? Next(DateOnly today)=>Episodes.Append(Scheduled)
        .OfType<Episode>().Where(e=>e.AirDate>=today && e.Number>0 && e.Season>0).OrderBy(e=>e.AirDate).FirstOrDefault();
}
internal record MatchOption(string Provider,int Id,string Title,string Year,string Original,string[]? Aliases=null)
{
    public string Preview {get;init;}="";
    public string Score {get;init;}="";
    public int Count {get;init;}
    public string Type {get;init;}="";
}

internal enum FetchIssue { None, Offline, NoMatch, Unclear, Unavailable, TokenRequired, TokenRejected, Review, ArtworkMissing, ArtworkUnavailable }

internal static class Metadata
{
    static readonly HttpClient http=new(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=12*1024*1024};
    public static volatile string Token=Environment.GetEnvironmentVariable("TMDB_READ_TOKEN")??"";
    internal static string ActiveTitle="",ActiveShow="";
    static readonly SemaphoreSlim work=new(1,1);
    const string Maze="https://api.tvmaze.com", Tmdb="https://api.themoviedb.org/3";
    const string Kitsu="https://kitsu.app/api/edge/anime";
    sealed class BadToken:Exception;
    static readonly SemaphoreSlim requests=new(1,1);
    static readonly Dictionary<string,long> due=new(StringComparer.OrdinalIgnoreCase);
    static async Task<JsonNode> Json(string url,CancellationToken ct)
    {
        await requests.WaitAsync(ct);
        try
        {
            string host=new Uri(url).Host;
            var wait=due.GetValueOrDefault(host)-Environment.TickCount64;
            if(wait>5000)throw new HttpRequestException("Provider cooling down",null,HttpStatusCode.TooManyRequests);
            if(wait>0)await Task.Delay((int)wait,ct);
            due[host]=Environment.TickCount64+480;
            return await Request(url,ct);
        }
        finally{requests.Release();}
    }
    static async Task<JsonNode> Request(string url,CancellationToken ct)
    {
        using var req=new HttpRequestMessage(HttpMethod.Get,url);
        req.Headers.UserAgent.ParseAdd("UTA/"+AppInfo.Version);
        if(url.StartsWith(Tmdb+"/"))req.Headers.Authorization=new("Bearer",Token);
        using var resp=await http.SendAsync(req,ct);
        if(resp.StatusCode==HttpStatusCode.TooManyRequests)
        {
            var delay=resp.Headers.RetryAfter?.Delta??(resp.Headers.RetryAfter?.Date-DateTimeOffset.UtcNow)??TimeSpan.FromMinutes(1);
            due[req.RequestUri!.Host]=Environment.TickCount64+(long)Math.Clamp(delay.TotalMilliseconds,1000,86400000);
        }
        if(url.StartsWith(Tmdb+"/",StringComparison.Ordinal)
            && resp.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)throw new BadToken();
        resp.EnsureSuccessStatusCode();
        return JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct))??new JsonArray();
    }
    static string S(JsonNode? n)=>n?.ToString()??"";
    static DateOnly? AirDate(JsonNode? n)=>DateOnly.TryParseExact(S(n),"yyyy-MM-dd",
        System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out var date)?date:null;
    static int N(JsonNode? n)=>int.TryParse(S(n),out var v)?v:0;
    static string Year(JsonNode? n)=>S(n).Split('-')[0];
    static string Plain(JsonNode? n)=>WebUtility.HtmlDecode(Regex.Replace(S(n),@"<[^>]*>",""));
    static string Img(JsonNode? n,string scale="w500")=>S(n)==""?"":"https://image.tmdb.org/t/p/"+scale+S(n);
    internal static string ManualQuery(string title,string provider)
    {
        var text=title.Trim();
        if(provider=="movie")return text;
        var first=Regex.Replace(text,@"(?i)\s+(?:season\s*0*1|1st\s+season|s01)$","").TrimEnd(' ', '-', ':');
        return first.Length>0?first:text;
    }
    public static async Task<List<MatchOption>> Search(string title,bool movie,CancellationToken ct,bool anime=false,Action<FetchIssue>? report=null,string? provider=null)
    {
        var options=new List<MatchOption>();
        string q=Uri.EscapeDataString(provider==null?title:ManualQuery(title,provider));
        int sources=0;
        FetchIssue failures=FetchIssue.None;
        void Failed(Exception ex)
        {
            var issue=Classify(ex);
            if(failures==FetchIssue.None || issue is FetchIssue.Offline or FetchIssue.TokenRejected)failures=issue;
        }
        if(provider==null?anime || movie:provider=="Kitsu")
        try{
            var list=(await Json(Kitsu+"?filter%5Btext%5D="+q,ct))["data"]!.AsArray();
            sources++;
            foreach(var row in list.Take(8)){
                var x=row!["attributes"]!;
                if(provider==null&&movie&&S(x["subtype"])!="movie")continue;
                var aliases=x["titles"]!.AsObject().Select(k=>S(k.Value)).Concat(x["abbreviatedTitles"]?.AsArray().Select(S)??[]).ToArray();
                options.Add(new("Kitsu",N(row["id"]),S(x["canonicalTitle"]),Year(x["startDate"]),S(x["titles"]?["ja_jp"]),aliases)
                    {Preview=S(x["posterImage"]?["medium"]??x["posterImage"]?["small"]),Score=S(x["averageRating"])+"%",Count=N(x["episodeCount"]),Type=S(x["subtype"])});
            }
        }catch(Exception ex)when(!ct.IsCancellationRequested){Failed(ex);}
        if(provider==null?!movie:provider=="TVmaze")
        try{
            var list=(await Json(Maze+"/search/shows?q="+q,ct)).AsArray();
            sources++;
            foreach(var n in list.Take(6))
            {
                var x=n!["show"]!;
                options.Add(new("TVmaze",N(x["id"]),S(x["name"]),Year(x["premiered"]),""){Preview=S(x["image"]?["medium"]),Score=S(x["rating"]?["average"]),Type=S(x["type"])});
            }
        }catch(Exception ex)when(!ct.IsCancellationRequested){Failed(ex);}
        if((provider is null or "tv" or "movie") && Token.Length>0)
        try{
            string type=provider??(movie?"movie":"tv");
            var data=await Json($"{Tmdb}/search/{type}?language=ar-SA&query={q}",ct);
            sources++;
            foreach(var n in data["results"]!.AsArray().Take(6))
            {
                var x=n!;
                options.Add(new(type,N(x["id"]),S(x["title"]??x["name"]),Year(x["release_date"]??x["first_air_date"]),S(x["original_title"]??x["original_name"])){Preview=Img(x["poster_path"]),Score=S(x["vote_average"]),Type=type});
            }
        }catch(Exception ex)when(!ct.IsCancellationRequested){Failed(ex);}
        report?.Invoke(options.Count>0?FetchIssue.None:
            failures==FetchIssue.TokenRejected?failures:
            sources==0 && failures!=FetchIssue.None?failures:
            (provider==null?movie:provider is "tv" or "movie") && Token==""?FetchIssue.TokenRequired:FetchIssue.NoMatch);
        return options;
    }
    public static async Task<Meta> Get(MatchOption opt,CancellationToken ct)
    {
        List<Episode> episodes=[];
        if(opt.Provider=="Kitsu")
        {
            var record=(await Json(Kitsu+"/"+opt.Id,ct))["data"]!["attributes"]!;
            int total=N(record["episodeCount"]);
            string genres="";
            try{
                var tags=(await Json($"{Kitsu}/{opt.Id}/genres",ct))["data"]!.AsArray();
                genres=string.Join(" · ",tags.Select(x=>S(x?["attributes"]?["name"])));
                for(int offset=0;offset<(total>0?Math.Min(total,100):20)&&!GameMode.Busy;offset+=20)
                {
                    var rows=(await Json($"{Kitsu}/{opt.Id}/episodes?page%5Blimit%5D=20&page%5Boffset%5D={offset}",ct))["data"]!.AsArray();
                    foreach(var row in rows)
                    {
                        var x=row!["attributes"]!;
                        episodes.Add(new(Math.Max(1,N(x["seasonNumber"])),N(x["number"]),S(x["canonicalTitle"]),N(x["length"]),S(x["thumbnail"]?["small"]),Plain(x["synopsis"])){AirDate=AirDate(x["airdate"])});
                    }
                    if(rows.Count<20)break;
                }
            }catch(Exception)when(!ct.IsCancellationRequested){}
            return new(opt.Title,opt.Original,Plain(record["synopsis"]),opt.Year,S(record["averageRating"])+"%",genres,S(record["status"]),
                N(record["episodeLength"]),Math.Max(1,episodes.Select(e=>e.Season).Distinct().Count()),total,S(record["posterImage"]?["medium"]??record["posterImage"]?["large"]??record["posterImage"]?["original"]),
                S(record["coverImage"]?["large"]??record["coverImage"]?["original"]),"https://kitsu.app/anime/"+opt.Id,opt.Aliases??[],episodes);
        }
        if(opt.Provider=="TVmaze")
        {
            var n=await Json($"{Maze}/shows/{opt.Id}?embed[]=episodes&embed[]=akas&embed[]=images",ct);
            var data=n["_embedded"]!;
            foreach(var row in data["episodes"]!.AsArray())
            {
                var x=row!;
                if(N(x["number"])>0)episodes.Add(new(N(x["season"]),N(x["number"]),S(x["name"]),N(x["runtime"]),S(x["image"]?["medium"]),Plain(x["summary"])){AirDate=AirDate(x["airdate"])});
            }
            string[] names=data["akas"]?.AsArray().Select(a=>S(a?["name"])).Distinct().ToArray()??[];
            var cover=data["images"]?.AsArray().FirstOrDefault(x=>S(x?["type"])=="background");
            return new(S(n["name"]),names.FirstOrDefault()??"",Plain(n["summary"]),Year(n["premiered"]),S(n["rating"]?["average"]),
                string.Join(" · ",n["genres"]!.AsArray().Select(S)),S(n["status"]),N(n["averageRuntime"]),episodes.Select(x=>x.Season).Distinct().Count(),
                episodes.Count,S(n["image"]?["medium"]??n["image"]?["original"]),S(cover?["resolutions"]?["original"]?["url"]),S(n["url"]),names,episodes){
                    Posters=data["images"]?.AsArray().Where(x=>S(x?["type"])=="poster")
                        .Select(x=>S(x?["resolutions"]?["medium"]?["url"]??x?["resolutions"]?["original"]?["url"]))
                        .Where(x=>x!="").Distinct().Take(8).ToArray()??[]
                };
        }
        string path=$"{Tmdb}/{opt.Provider}/{opt.Id}";
        var t=await Json(path+"?language=ar-SA&append_to_response=alternative_titles,translations,images&include_image_language=ar,en,ja,null",ct);
        var aliases=(t["alternative_titles"]?["titles"]??t["alternative_titles"]?["results"])?.AsArray().Select(x=>S(x?["title"])).ToList()??[];
        aliases.Add(opt.Original);
        foreach(var lang in t["translations"]?["translations"]?.AsArray()??[])
            if(S(lang?["iso_639_1"]) is "en" or "ar" or "ja")aliases.Add(S(lang?["data"]?["title"]??lang?["data"]?["name"]));
        if(opt.Provider=="tv")
            foreach(var season in t["seasons"]!.AsArray().Where(s=>N(s?["season_number"])>0))
            {
                if(GameMode.Busy)break;
                int no=N(season!["season_number"]);
                await Task.Delay(260,ct);
                var list=await Json($"{path}/season/{no}?language=ar-SA",ct);
                foreach(var ep in list["episodes"]!.AsArray())
                    episodes.Add(new(no,N(ep!["episode_number"]),S(ep["name"]),N(ep["runtime"]),Img(ep["still_path"],"w300"),S(ep["overview"])){AirDate=AirDate(ep["air_date"])});
            }
        return new(opt.Title,opt.Original,S(t["overview"]),opt.Year,S(t["vote_average"]),string.Join(" · ",t["genres"]!.AsArray().Select(a=>S(a?["name"]))),
            S(t["status"]),N(t["runtime"]),N(t["number_of_seasons"]),N(t["number_of_episodes"]),Img(t["poster_path"]),Img(t["backdrop_path"],"w780"),
            $"https://www.themoviedb.org/{opt.Provider}/{opt.Id}",aliases.Where(x=>x!="").Distinct().ToArray(),episodes){
                CollectionId=N(t["belongs_to_collection"]?["id"])>0?"tmdb:"+S(t["belongs_to_collection"]?["id"]):"",
                CollectionName=S(t["belongs_to_collection"]?["name"]),
                Scheduled=t["next_episode_to_air"] is {} next?
                    new Episode(N(next["season_number"]),N(next["episode_number"]),"",0,"",""){AirDate=AirDate(next["air_date"])}:null,
                Posters=t["images"]?["posters"]?.AsArray().Select(x=>Img(x?["file_path"])).Where(x=>x!="").Distinct().Take(8).ToArray()??[]
            };
    }
    public static string ArtPath(Catalog db,string url)=>Path.Combine(db.Folder,"Art",Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))+".jpg");
    public static async Task<string> Art(Catalog db,string url,CancellationToken ct)
    {
        if(!Uri.TryCreate(url,UriKind.Absolute,out var u) || u.Scheme!="https" || u.Host is not ("static.tvmaze.com" or "image.tmdb.org" or "media.kitsu.app" or "media.kitsu.io"))return "";
        if(u.Host=="media.kitsu.io")u=new UriBuilder(u){Host="media.kitsu.app"}.Uri;
        string file=ArtPath(db,url);
        if(File.Exists(file))return file;
        if(GameMode.Busy)return "";
        var dir=Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var bytes=await http.GetByteArrayAsync(u,ct);
        if(bytes.Length<8||bytes.Length>10_000_000)return "";
        var jpg=bytes[0]==0xff&&bytes[1]==0xd8&&bytes[2]==0xff;
        var png=bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10});
        if(!jpg&&!png)return "";
        var temp=file+"."+Guid.NewGuid()+".tmp";
        try{await File.WriteAllBytesAsync(temp,bytes,ct);File.Move(temp,file,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
        if(dir.GetFiles("*.jpg").Sum(x=>x.Length)>256L*1024*1024)
            foreach(var x in dir.GetFiles("*.jpg").OrderBy(x=>x.LastWriteTimeUtc).Take(20))x.Delete();
        return file;
    }
    public static FetchIssue Classify(Exception ex)
    {
        if(ex is BadToken)return FetchIssue.TokenRejected;
        if(!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable() ||
            ex is HttpRequestException{HttpRequestError:HttpRequestError.NameResolutionError})return FetchIssue.Offline;
        return FetchIssue.Unavailable;
    }
    static void SetStatus(Work w, FetchIssue issue)
    {
        w.Issue=issue;
        w.RefreshRequested=false;
        w.PosterOnly=false;
        w.Checked=DateTime.UtcNow;
        w.RetryAt=default;
        if(issue is FetchIssue.Offline or FetchIssue.Unavailable or FetchIssue.ArtworkUnavailable)
        {
            w.Failures++;
            if(w.Failures<=2)w.RetryAt=w.Checked.AddMinutes(w.Failures==1?3:12);
        }
        else w.Failures=0;
    }
    internal static bool MissingPoster(Catalog db,Work work,Asset file)
    {
        if(File.Exists(work.Poster))return false;
        if(work.PosterUrl!="")return !File.Exists(ArtPath(db,work.PosterUrl));
        if(work.Data?.Poster is {Length:>0} url && File.Exists(ArtPath(db,url)))return false;
        string dir=Path.GetDirectoryName(file.Path)??"";
        return !File.Exists(Path.ChangeExtension(file.Path,".jpg")) &&
            !File.Exists(Path.Combine(dir,"poster.jpg")) && !File.Exists(Path.Combine(dir,"folder.jpg"));
    }

    public static void Refresh(Catalog db,IEnumerable<string> keys,bool posterOnly=false)
    {
        db.Batch(()=>{
            foreach(string key in keys.Distinct())
            {
                var w=db.For(key);
                w.PosterOnly=posterOnly;
                w.RefreshRequested=true;w.Checked=default;w.Failures=0;w.RetryAt=default;w.Issue=FetchIssue.None;
                db.Put(key,w);
            }
        });
    }
    // Compare and write in one transaction, never holding the database during HTTP.
    // A refresh belongs to its original pin. Explicit user actions have no precondition.
    internal static bool UpdateIfCurrent(Catalog db,string key,MatchOption? expected,Action<Work> update)
    {
        bool applied=false;
        db.Batch(()=>{
            var w=db.For(key);
            if(expected!=null && (w.Pinned?.Provider!=expected.Provider || w.Pinned.Id!=expected.Id))return;
            update(w);
            db.Put(key,w);
            applied=true;
        });
        return applied;
    }
    public static void Unpin(Catalog db,string key)=>UpdateIfCurrent(db,key,null,w=>{
        w.Pinned=null;
        w.Data=null;
        w.Candidates=[];
        w.PosterUrl="";
        w.PosterOnly=false;
        w.RefreshRequested=true;
        w.Checked=default;
        w.Failures=0;
        w.RetryAt=default;
        w.Issue=FetchIssue.None;
    });
    internal static async Task Match(Catalog db,string key,MatchOption option,CancellationToken ct)
    {
        await work.WaitAsync(ct);
        try{await Assign(db,key,option,ct);}
        finally{work.Release();}
    }
    public static Task Assign(Catalog db,string key,MatchOption option,CancellationToken ct)=>
        ApplyResponse(db,key,option,Get(option,ct),ct,refresh:false);

    internal static async Task ApplyResponse(Catalog db,string key,MatchOption option,Task<Meta> response,CancellationToken ct,bool refresh)
    {
        var meta=await response;
        ct.ThrowIfCancellationRequested();
        if(!UpdateIfCurrent(db,key,refresh?option:null,w=>{
            w.Pinned=option;w.Data=meta;w.Candidates=[];
        }))return;
        await Artwork(db,key,meta,ct,option);
    }
    static async Task Artwork(Catalog db,string key,Meta meta,CancellationToken ct,MatchOption? expected)
    {
        var issue=meta.Poster==""?FetchIssue.ArtworkMissing:FetchIssue.None;
        if(meta.Poster!="")
        {
            try{if(await Art(db,meta.Poster,ct)=="")issue=FetchIssue.ArtworkUnavailable;}
            catch(Exception)when(!ct.IsCancellationRequested){issue=FetchIssue.ArtworkUnavailable;}
        }
        try{if(meta.Backdrop!="")await Art(db,meta.Backdrop,ct);}
        catch(Exception)when(!ct.IsCancellationRequested){}
        UpdateIfCurrent(db,key,expected,w=>{
            if(w.Data?.Poster==meta.Poster)SetStatus(w,issue);
        });
    }
    public static bool Eligible(Asset a)=>a.Kind is not ("subs" or "local" or "unmatched") && a.Name.Part!="Extra";
    public static async Task<bool> Next(Catalog db,CancellationToken ct)
    {
        if(!await work.WaitAsync(0,ct))return false;
        try
        {
            var works=db.All<Work>();
            var now=DateTime.UtcNow;
            var asset=db.Recognized().Where(a=>Eligible(a)||a.Kind!="subs"&&works.TryGetValue(a.Show,out var entry)
                && (entry.RefreshRequested||entry.RetryAt!=default)).DistinctBy(x=>x.Show).FirstOrDefault(x=>{
                if(!works.TryGetValue(x.Show,out var w))return true;
                if(w.RetryAt!=default)return w.RetryAt<=now;
                if(w.Failures>2)return false;
                return w.Checked<now.AddDays(w.Data==null?-3:-25);
            });
            if(asset==null)return false;
            var saved=db.For(asset.Show);
            string title=saved.Title!=""?saved.Title:MediaName.Display(asset.Name.Title);
            ActiveTitle=title;
            Volatile.Write(ref ActiveShow,asset.Show);
            try{
                if(saved.PosterOnly && saved.PosterUrl!="")
                {
                    var art=await Art(db,saved.PosterUrl,ct);
                    UpdateIfCurrent(db,asset.Show,saved.Pinned,fresh=>{
                        if(fresh.PosterUrl==saved.PosterUrl)
                            SetStatus(fresh,art==""?FetchIssue.ArtworkUnavailable:FetchIssue.None);
                    });
                }
                else if(saved.PosterOnly && saved.Data is {} cached && (cached.Poster!="" || saved.Pinned!=null))
                {
                    string url=cached.Poster;
                    bool found=false;
                    if(url!="")
                    {
                        try{found=await Art(db,url,ct)!="";}
                        catch(HttpRequestException ex)when(ex.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone){}
                    }
                    if(!found && saved.Pinned!=null && !GameMode.Busy)
                    {
                        string fresh=(await Get(saved.Pinned,ct)).Poster;
                        if(fresh!=url)
                        {
                            url=fresh;
                            found=url!="" && await Art(db,url,ct)!="";
                        }
                    }
                    var problem=found?FetchIssue.None:url==""?FetchIssue.ArtworkMissing:FetchIssue.ArtworkUnavailable;
                    UpdateIfCurrent(db,asset.Show,saved.Pinned,latest=>{
                        if(!latest.PosterOnly || latest.Pinned?.Id!=saved.Pinned?.Id || latest.Data is not {} data)return;
                        if(problem==FetchIssue.None)latest.Data=data with{Poster=url};
                        SetStatus(latest,problem);
                    });
                }
                else if(saved.Issue==FetchIssue.ArtworkUnavailable && saved.Data is {} meta)await Artwork(db,asset.Show,meta,ct,saved.Pinned);
                else if(saved.Pinned!=null)await ApplyResponse(db,asset.Show,saved.Pinned,Get(saved.Pinned,ct),ct,refresh:true);
                else await Identify(db,asset,title,ct);
            }
            catch(Exception ex)when(!ct.IsCancellationRequested){
                UpdateIfCurrent(db,asset.Show,saved.Pinned,w=>SetStatus(w,Classify(ex)));
            }
            return true;
        }
        finally{Volatile.Write(ref ActiveShow,"");ActiveTitle="";work.Release();}
    }
    internal static bool MatchesTitle(MatchOption candidate,string normal,int year)=>
        normal.Length>=2 && (year==0||candidate.Year==year.ToString()) &&
        (MediaName.Normalize(candidate.Title)==normal||MediaName.Normalize(candidate.Original)==normal||
         candidate.Aliases?.Any(t=>MediaName.Normalize(t)==normal)==true);

    static async Task Identify(Catalog db,Asset a,string title,CancellationToken ct)
    {
        var normal=MediaName.Normalize(title);
        var issue=FetchIssue.Unclear;
        List<MatchOption> results=[];
        if(normal.Length>=2 && title.Any(char.IsLetter))
        {
            bool film=a.Kind=="movies" || a.Kind=="anime" && a.Name.Episode==0;
            bool anime=a.Kind=="anime" || a.Kind=="series" && a.Name.Season<0;
            results=await Search(title,film,ct,anime,value=>issue=value);
            var matches=results.Where(m=>MatchesTitle(m,normal,a.Name.Year)).ToList();
            if(matches.Count==0 && issue is FetchIssue.None or FetchIssue.NoMatch or FetchIssue.TokenRequired)
            {
                // One fallback query at most. Retain original candidates for manual review.
                var known=db.For(a.Show);
                var aliases=known.Aliases.Concat(known.Data?.Names??[]).Append(MediaName.PartAlias(title)??"")
                    .Append(a.Name.Title).Append(title.Replace("&"," and "))
                    .Append(Regex.Replace(title,@"\band\b","&",RegexOptions.IgnoreCase))
                    .Select(MediaName.Display)
                    .Where(x=>x.Length>=3 && x.Any(char.IsLetter) && MediaName.Normalize(x)!=normal).Distinct().ToArray();
                var alias=aliases.FirstOrDefault();
                if(alias!=null&&!GameMode.Busy)
                {
                    var alternate=MediaName.Normalize(alias);
                    matches=results.Where(m=>aliases.Any(t=>MatchesTitle(m,MediaName.Normalize(t),a.Name.Year))).ToList();
                    if(matches.Count==0)
                    {
                        var extra=await Search(alias,film,ct,anime,value=>issue=value);
                        results=results.Concat(extra).DistinctBy(m=>(m.Provider,m.Id)).ToList();
                        matches=extra.Where(m=>MatchesTitle(m,alternate,a.Name.Year)||MatchesTitle(m,normal,a.Name.Year)).ToList();
                    }
                }
            }
            // A live-action remake on another provider need not disqualify a single
            // exact anime match. Keep all results available for manual correction.
            if(a.Kind=="anime" && matches.Count(x=>x.Provider=="Kitsu")==1)
                matches=matches.Where(x=>x.Provider=="Kitsu").ToList();
            if(matches.Count==0 && title.Length>=6 && MediaName.PartAlias(title)==null)
                matches=results.Where(m=>m.Title.StartsWith(title+":",StringComparison.OrdinalIgnoreCase)&&(a.Name.Year==0||m.Year==a.Name.Year.ToString())).ToList();
            if(matches.Count>0 && matches.GroupBy(m=>m.Provider).All(g=>g.Count()==1) && matches.Select(m=>m.Year).Where(y=>y!="").Distinct().Count()<=1)
            {
                foreach(var candidate in matches.OrderBy(m=>a.Kind switch{
                    "movies"=>m.Provider=="movie"?0:1,
                    "anime"=>m.Provider=="Kitsu"?0:1,
                    _=>m.Provider=="TVmaze"?0:1}))
                {
                    try{await Assign(db,a.Show,candidate,ct);return;}
                    catch(Exception ex)when(!ct.IsCancellationRequested){issue=Classify(ex);}
                }
            }
            else if(matches.Count==0 && film && Token=="" && results.Count>0)issue=FetchIssue.TokenRequired;
            else if(results.Count>0)issue=FetchIssue.Review;
        }
        var w=db.For(a.Show);
        w.Candidates=results;SetStatus(w,issue);db.Put(a.Show,w);
    }
    public static string? Rating(string? raw)
    {
        if(string.IsNullOrWhiteSpace(raw))return null;
        var culture=System.Globalization.CultureInfo.InvariantCulture;
        if(!double.TryParse(raw.Trim().TrimEnd('%'),System.Globalization.NumberStyles.Float,culture,out var value)||!double.IsFinite(value)||value<=0)return null;
        if(raw.TrimEnd().EndsWith('%')||value>10)value/=10;
        return Math.Clamp(value,0,10).ToString("0.0",culture)+"/10";
    }
}
