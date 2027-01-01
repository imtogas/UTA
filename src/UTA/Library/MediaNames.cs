using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace UTA.Library;

internal sealed record Root(string Path,string Kind,string Label,string Pair="");
internal sealed record MediaName(string Title,int Year,int Season,int Episode,int End,string Part,string Quality,string Group,string Lang)
{
    public string Key=>Normalize(Title);
    public string Slot=>Part!=""?$"{Part} {Episode}":Episode==0?"Film":(Season<0?"#":$"S{Season:00}E")+Episode.ToString("00")+(End>Episode?"–"+End:"");
    public static string Normalize(string s)=>Regex.Replace(s.Normalize(NormalizationForm.FormKC).ToLowerInvariant().Replace('أ','ا').Replace('إ','ا').Replace('آ','ا'),@"[^\p{L}\p{Nd}]","");
    public static string Initials(string s)=>string.Concat(Regex.Matches(s.ToLowerInvariant(),@"[\p{L}\d]+").Select(m=>m.Value[0]));
    // Clean display and lookup text without changing existing catalog keys.
    public static string Display(string value)
    {
        var label=Regex.Replace(value,@"^\[[^\]]+\]\s*|\s*\[(?=[^\]]*(?:\d{3,4}p|x26[45]|HEVC|AV1|BluRay|WEB|AAC|bit|Audio))[^\]]+\]","",Rx);
        label=Regex.Replace(label,@"\s*\([^)]*(?:\d{3,4}p|x26[45]|HEVC|10[- ]?bit|BluRay|WEB-DL|AAC)[^)]*\)\s*$","",Rx).Trim();
        label=Regex.Replace(label,@"(?<=\((?:19|20)\d{2}\))\s*\[[^\]]{1,48}\]\s*$","",Rx);
        var tech=Find(label,@"(?:\s|[._])(?:1080p|2160p|720p|4K|WEB[- .]?DL|WEBRip|Blu[- .]?Ray|BDRip|x26[45]|h[. ]?26[45]|HEVC|AV1|10[- ]?bit|Dual[- ]?Audio|AAC|DDP|Remux|FLAC)(?=[^\p{L}\d]|$)");
        if(tech.Success)label=label[..tech.Index];
        label=Regex.Replace(label,@"\s+\((?:19|20)\d{2}\)\s*$","").Trim(' ','_','-','–','—');
        return label.Length==0?value:label;
    }
    const RegexOptions Rx=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    // Only fixed grammar patterns enter this cache. Never retain file names or matches.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string,Regex> grammar=new();
    static Regex Rule(string pattern)=>grammar.GetOrAdd(pattern,static p=>new Regex(p,Rx,TimeSpan.FromMilliseconds(120)));
    static Match Find(string value,string pattern)=>Rule(pattern).Match(value);
    public static string FolderTitle(string path)
    {
        var parent=new FileInfo(path).Directory;
        while(parent!=null && Find(parent.Name,@"^(?:s(?:eason)?\s*\d+|subs?|subtitles?|extras?|trailers?|ar|ara|arabic|eng|en|الموسم\s*\d+|ترجمة|ترجمات|[0-9]{3,4}p|specials?|ova)$").Success)parent=parent.Parent;
        return parent?.Name??"";
    }
    const string SplitPart=@"(?<![\p{L}\d])(?:part|cour|pt)\s*\.?\s*(?<n>\d{1,3}|VIII|VII|VI|IV|IX|III|II|V|X|I)(?![\p{L}\d])|第\s*(?<n>\d+)\s*クール";
    const string SeasonMarker=@"(?<![\p{L}\d])(?:(?:season|s|الموسم)\s*(?<n>\d{1,3})|(?<n>\d{1,3})(?:st|nd|rd|th)\s+season)(?![\p{L}\d])|第\s*(?<n>\d{1,3})\s*期";
    public static string? PartAlias(string name)
    {
        var p=Find(name,SplitPart).Groups["n"];
        if(!p.Success)return null;
        string[] roman=["","I","II","III","IV","V","VI","VII","VIII","IX","X"];
        var number=int.TryParse(p.Value,out int value)?value:Array.IndexOf(roman,p.Value.ToUpperInvariant());
        if(number<1||number>=roman.Length)return null;
        return name[..p.Index]+(value>0?roman[number]:number.ToString())+name[(p.Index+p.Length)..];
    }
    // Mask structural numbers without shifting the offsets used to recover the original title.
    static string Protect(string core,string folder)
    {
        var chars=core.ToCharArray();
        foreach(string pattern in new[]{SplitPart,SeasonMarker})
            foreach(Match m in Regex.Matches(core,pattern,Rx))
                for(int i=m.Index;i<m.Index+m.Length;i++)if(char.IsDigit(chars[i]))chars[i]='~';
        // A spaced release separator follows the title, even when the title ends in a number.
        var separator=Find(core,@"(?<n>\d+)\s+-\s+\d{1,5}(?:v\d+)?(?:\s*-\s*\d+)?$");
        if(separator.Success&&!core[..separator.Index].TrimEnd().EndsWith('-'))
            Array.Fill(chars,'~',separator.Index,separator.Groups["n"].Length);
        var trailing=Find(core,@"(?<!\d)\d{1,5}(?=\s+[-–—]\s+\d+|$)");
        if(trailing.Success && trailing.Index>0 && Normalize(core[..(trailing.Index+trailing.Length)])==Normalize(Display(folder)))
            Array.Fill(chars,'~',trailing.Index,trailing.Length);
        return new(chars);
    }
    public static MediaName Parse(string path,string kind)
    {
        string file=Path.GetFileName(path);
        var tags=new Dictionary<string,string>();
        if(kind!="movies")
        {
            try{foreach(var t in AnitomySharp.AnitomySharp.Parse(file))tags.TryAdd(t.Category.ToString(),t.Value);}
            catch(Exception e) when(e is not OutOfMemoryException){ /* fall back to explicit episode grammar */ }
        }
        string raw=Path.GetFileNameWithoutExtension(file);
        foreach(char c in raw.Where(char.IsDigit).Distinct().ToArray()) raw=raw.Replace(c,(char)('0'+CharUnicodeInfo.GetDigitValue(c)));
        string folder=FolderTitle(path);
        var parentDir=new FileInfo(path).Directory;
        var folderSeason=Find(folder,SeasonMarker);
        if(folderSeason.Success&&folderSeason.Length==folder.Length&&parentDir?.Parent!=null)folder=parentDir.Parent.Name;
        var folderPart=Find(folder,SplitPart);
        if(folderPart.Success&&folderPart.Length==folder.Length&&parentDir?.Parent!=null)folder=parentDir.Parent.Name+" "+folder;
        string group=Find(raw,@"^\[([^\]]+)\]").Groups[1].Value;
        if(group=="")group=tags.GetValueOrDefault("ElementReleaseGroup","");
        string quality=Find(raw,@"(?<!\d)(?:\d{3,4}p|[48]k)(?!\d)").Value;
        string year=Find(raw,@"(?<!\d)(?:19[2-9]\d|20[0-3]\d)(?![\dp])").Value;
        int.TryParse(year,out int y);
        string lang=Find(raw+" "+Path.GetFileName(Path.GetDirectoryName(path)),@"(?<![\p{L}\d])(ar(?:a|abic)?|عرب[يية]*|en(?:g|glish)?|jpn|ja|es|fr)(?![\p{L}\d])").Value.ToLowerInvariant();
        lang=lang.StartsWith("ar")||lang.StartsWith("ع")?"ar":lang.StartsWith("en")?"en":lang;
        string clean=Regex.Replace(raw,@"\b(Season|Episode|Ep|S|E)\s*[\[(](\d{1,5})[\])]","$1 $2",Rx);
        clean=Regex.Replace(clean,@"[\[(]((?:part|cour|season)\s+(?:\d+|[IVX]+))[\])]"," $1 ",Rx);
        string core=Regex.Replace(clean,@"\[[^\]]*\]|\([^\)]*\)|[._]+"," ").Trim();
        core=Regex.Replace(core,@"(?:^|\s)(?:BD(?:2160|1080|720)p|2160p|1080p|720p|480p|[48]K|WEB[ -]?DL|bluray|HEVC|AV1|x26[45]|H26[45]|10bit|HDR10?|BDRip|AAC|Dual[ -]Audio|FLAC)\b.*$","",Rx).Trim();
        core=Regex.Replace(core,@"\s+(?:ar|ara|arabic|english|en|eng|jpn|forced|default|عربي|عربية)$","",Rx).Trim();
        core=Regex.Replace(core,@"\s+"," ").Replace('–','-').Replace('—','-');
        core=core.TrimEnd(' ','-','–','—');
        var extra=Find(core,@"(?:^|\s|-)(?:creditless\s*)?(?<type>NCOP|NCED|Opening|Ending|OP|ED|Trailers?|Behind the Scenes|Teaser|PV)(?:\s*\d{1,2})?(?:v\d)?$");
        if(extra.Success && !(extra.Index==0 && Find(core,@"^OP\s*\d+$").Success && kind=="subs"))core=core[..extra.Index].Trim(' ','-');
        else extra=Match.Empty;
        core=Regex.Replace(core,@"\s*[- ]\s*(?:\d{1,2}(?:th|st|rd|nd) anniversary|complete|remux|director'?s cut|extended edition)$","",Rx);
        var parent=Find(Path.GetDirectoryName(path)??"", @"(?:^|[\\/])(?:s(?:eason)?|الموسم)[ ._-]*(\d{1,3})(?:[\\/]|$)");
        int season=parent.Success?int.Parse(parent.Groups[1].Value):folderSeason.Success?int.Parse(folderSeason.Groups["n"].Value):-1;
        var protectedTitle=Protect(core,folder);
        int episode=0,end=0; string part="";
        var match=Find(core,@"(?<![\p{L}\d])(?:s(?:eason)?\s*(?<s>\d{1,3})\s*[- ]*e(?:p(?:isode)?)?|(?<s>\d{1,3})x|الموسم\s*(?<s>\d+)\s*الحلقة)\s*(?<e>\d{1,5})(?:\s*(?:-|e)\s*e?(?<end>\d{1,5}))?");
        if(!match.Success)match=Find(core,@"(?<![\p{L}\d])(?<part>ova|oad|ona|specials?|sp|bonus|خاص(?:ة)?)\s*[-# ]*(?<e>\d{1,4})?(?!\p{L})");
        if(!match.Success)match=Find(core,@"(?<![\p{L}\d])(?:episode|ep|e|الحلقة|حلقة|#)\s*[-# ]*(?<e>\d{1,5})(?:\s*-\s*(?<end>\d{1,5}))?");
        if(!match.Success)match=Find(core,@"第\s*(?<e>\d{1,5})\s*話");
        if(!match.Success && kind!="movies" && !Find(core,@"\b(?:movie|film|volume|vol)\s+\d+\s*$").Success)
        {
            var number=Find(protectedTitle,@"(?:^|\s|-)(?<e>\d{1,5})(?:v\d)?(?:\s*-\s*(?<end>\d{1,5}))?\s*$");
            if(number.Success && (number.Groups["e"].Value!=year || core[..number.Index].TrimEnd().EndsWith('-')))match=number;
        }
        string title=core;
        if(match.Success)
        {
            title=core[..match.Index];
            if(int.TryParse(match.Groups["s"].Value,out var s))season=s;
            int.TryParse(match.Groups["e"].Value,out episode);
            int.TryParse(match.Groups["end"].Value,out end);
            string special=match.Groups["part"].Value.ToUpperInvariant();
            if(special!="" || season==0 || Find(Path.GetDirectoryName(path)??"", @"[\\/](OVA|Specials?)(?:[\\/]|$)").Success)
            {part=special is "OVA" or "OAD" or "ONA"?special:"Special";season=0;if(episode==0)episode=1;}
        }
        else if(kind=="anime" && protectedTitle==core && !Find(core,@"\b(?:movie|film|volume|vol)\s+\d+\b").Success && tags.TryGetValue("ElementEpisodeNumber",out var number) && number!=year && int.TryParse(number,out var e))
        { episode=e;title=tags.GetValueOrDefault("ElementAnimeTitle",title); }
        var suffix=Find(title,SeasonMarker);
        if(suffix.Success&&episode>0&&part==""){
            if(!match.Groups["s"].Success)season=int.Parse(suffix.Groups["n"].Value);
            title=title.Remove(suffix.Index,suffix.Length);
        }
        if(year!=""&&(match.Groups["e"].Value==year||title.Trim()==year))y=0;
        if(y!=0&&title.Trim()!=year)title=Regex.Replace(title,@"\b"+y+@"\b\s*$","");
        title=Regex.Replace(title.Trim(' ','-','–','—'),@"\s+"," ");
        if(title.Length==0 || Normalize(title) is "episode" or "ep" or "arabic" or "ara" or "ar" or "الحلقة")title=folder;
        if(title=="")title=raw;
        if(episode>0&&folderPart.Success&&!Find(title,SplitPart).Success&&Normalize(folder.Replace(folderPart.Value,""))==Normalize(title))
            title=folder;
        if(title==folder)
        {
            var folderYear=Find(folder,@"\b(?:19|20)\d{2}\b");
            if(y==0 && folderYear.Success)int.TryParse(folderYear.Value,out y);
            title=Display(folder);
        }
        if(extra.Success || Find(Path.GetFileName(Path.GetDirectoryName(path))??"", @"^(extras?|trailers?|bonus)$").Success && part=="")
        {part="Extra";episode=end=0;}
        if(episode==0)season=-1;
        if(end<episode || end-episode>24)end=episode;
        return new(title,y,season,episode,end,part,quality,group,lang);
    }
}
internal sealed record Asset(string Path,string Root,string Kind,long Stamp,long Size,DateTime Added,MediaName Name,
    double Seconds=0,int Height=0,string Codec="",string Audio="",string Embedded="")
{
    public MediaName? SubtitleName{get;init;}
    public int BitDepth{get;init;}
    public string Hdr{get;init;}="";
    public string? Identity{get;init;}
    public string Show=>Identity??Kind+"|"+Name.Key+(Name.Year>0 && Name.Episode==0?"|"+Name.Year:"");
    public string Quality=>Name.Quality!=""?Name.Quality:Height>0?Height+"p":"—";
}
internal record Link(Asset Sub,int Score,string Reason);
internal sealed class Matcher(IEnumerable<Asset> files,IEnumerable<Root>? roots=null)
{
    readonly Dictionary<string,string> pairs=(roots??[]).Where(r=>r.Kind=="subs"&&r.Pair!="").ToDictionary(r=>r.Path,r=>r.Pair,StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> single=files.Where(a=>a.Kind!="subs").GroupBy(a=>a.Root).Where(g=>!g.Select(x=>x.Show).Distinct().Skip(1).Any()).Select(g=>g.Key).ToHashSet();
    readonly ILookup<int,Asset> byNumber=files.Where(a=>a.Kind=="subs").ToLookup(a=>a.Name.Episode);
    readonly Dictionary<string,Asset> subs=files.Where(a=>a.Kind=="subs").ToDictionary(a=>a.Path,StringComparer.OrdinalIgnoreCase);
    readonly HashSet<(string,int)> multi=files.Where(a=>a.Kind!="subs").GroupBy(a=>(a.Show,a.Name.Episode)).Where(g=>g.Select(a=>a.Name.Season).Distinct().Skip(1).Any()).Select(g=>g.Key).ToHashSet();
    readonly HashSet<(string,int)> repeated=files.Where(a=>a.Kind!="subs").GroupBy(a=>(a.Name.Key,a.Name.Episode)).Where(g=>g.Select(a=>a.Show).Distinct().Skip(1).Any()).Select(g=>g.Key).ToHashSet();
    readonly HashSet<(string,int)> videoTitles=files.Where(a=>a.Kind!="subs").Select(x=>(x.Name.Key,x.Name.Episode)).ToHashSet();
    readonly HashSet<string> titles=files.Where(a=>a.Kind!="subs").Select(x=>x.Name.Key).ToHashSet();
    readonly Dictionary<string,int> initials=files.Where(a=>a.Kind!="subs").GroupBy(a=>MediaName.Initials(a.Name.Title)).ToDictionary(g=>g.Key,g=>g.Select(x=>x.Show).Distinct().Count());
    public List<Link> Find(Asset movie,Work w)
    {
        var v=movie.SubtitleName??movie.Name;
        var names=w.Aliases.Concat(w.Data?.Names??[]).Append(w.Data?.Title??"").Append(v.Title).Append(w.Title).Where(n=>n!="").Select(MediaName.Normalize).ToHashSet();
        var initial=MediaName.Initials(v.Title);
        int absolute=v.Season>0 && w.Offset.TryGetValue(v.Season,out var skip)?v.Episode+skip:v.Episode;
        var pool=byNumber[v.Episode].Concat(byNumber[absolute]);
        if(v.Season<0)foreach(var off in w.Offset.Values)pool=pool.Concat(byNumber[v.Episode-off]);
        var results=new List<Link>();
        foreach(var sub in pool.DistinctBy(a=>a.Path))
        {
            var s=sub.Name;
            if(s.Part!=v.Part || s.End-s.Episode!=v.End-v.Episode || (v.Year>0&&s.Year>0&&s.Year!=v.Year))continue;
            if(v.Season>=0 && s.Season>=0 && (s.Season!=v.Season || s.Episode!=v.Episode))continue;
            bool mapped=v.Season>0 && s.Season<0 && w.Offset.ContainsKey(v.Season) && s.Episode==absolute ||
                s.Season>0 && v.Season<0 && w.Offset.TryGetValue(s.Season,out int d) && v.Episode==s.Episode+d;
            if(!mapped && v.Episode!=s.Episode)continue;
            bool paired=pairs.TryGetValue(sub.Root,out var pairedRoot);
            if(paired && pairedRoot!=movie.Root)continue;
            bool ambiguous=!mapped && v.Season!=s.Season && (Math.Max(v.Season,s.Season)>1 ||
                multi.Contains((movie.Show,v.Episode)));
            bool alias=names.Contains(s.Key);
            bool shortName=initial.Length>=2 && s.Key==initial && !titles.Contains(s.Key) && initials.GetValueOrDefault(initial)==1;
            bool folder=names.Contains(MediaName.Normalize(MediaName.FolderTitle(sub.Path)));
            bool prefix=s.Key.Length>=4 && v.Key.Length>=4 && (s.Key.StartsWith(v.Key)||v.Key.StartsWith(s.Key));
            int score=alias?95:shortName?89:paired&&single.Contains(movie.Root)&&v.Episode!=0?88:folder?75:prefix?66:35;
            if(s.Group!="" && v.Group!="" && s.Group.Equals(v.Group,StringComparison.OrdinalIgnoreCase))score+=4;
            if(s.Quality!="" && v.Quality!="" && s.Quality!=v.Quality)score-=12;
            if(v.Key!=s.Key && videoTitles.Contains((s.Key,s.Episode)))score=Math.Min(74,score);
            if(ambiguous || (v.Episode==0 && (!alias || v.Year!=s.Year)) ||
               (s.Key.Length<2 && !alias))score=Math.Min(score,65);
            if(v.Year==0 && s.Year==0 && repeated.Contains((v.Key,v.Episode)))score=Math.Min(score,74);
            // A shared directory alone cannot resolve a season or release conflict.
            results.Add(new(sub,score,ambiguous?"Season?":mapped?"Absolute":alias?"Title":shortName?"Alias":paired?"Pair":folder?"Folder":"Review"));
        }
        return results.OrderByDescending(r=>r.Sub.Name.Lang=="ar").ThenByDescending(r=>r.Score).ToList();
    }
    public Link? Pick(Asset movie,Work w,string? subtitlePriority=null)
    {
        if(w.Links.TryGetValue(movie.Path,out var chosen))
            return chosen==""?null:new(subs.GetValueOrDefault(chosen)??new Asset(chosen,"","subs",0,0,default,MediaName.Parse(chosen.Split('|').Last(),"subs")),100,"Manual");
        var matches=Find(movie,w);
        var high=matches.Where(x=>x.Score>=85).OrderByDescending(x=>(subtitlePriority??w.Sub).StartsWith(x.Sub.Name.Lang,StringComparison.OrdinalIgnoreCase) && x.Sub.Name.Lang!="").ThenByDescending(x=>x.Score).ToArray();
        if(high.Length==0)return null;
        if(high.Skip(1).Any(x=>x.Sub.Name.Lang==high[0].Sub.Name.Lang && high[0].Score-x.Score<3))return null;
        return high[0];
    }
}
