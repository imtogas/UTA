using System.Runtime.InteropServices;
using System.Text.Json;
using System.Diagnostics;
using FFmpeg.AutoGen;
using UTA.Engine.Share;
using UTA.Player;

namespace UTA.Library;

internal sealed class Work
{
    public string Title{get;set;}="";
    public List<string> Aliases{get;set;}=[];
    public Dictionary<int,int> Offset{get;set;}=[];
    public Dictionary<string,string> Links{get;set;}=[];
    public bool Favorite{get;set;}
    public bool Later{get;set;}
    public string Audio{get;set;}="";
    public string Sub{get;set;}="ara,ar,eng,en";
    public string Picture{get;set;}="";
    public Picture? PictureSettings{get;set;}
    public int Intro{get;set;}
    public int Ending{get;set;}
    public string Poster{get;set;}="";
    public string PosterUrl{get;set;}="";
    public Meta? Data{get;set;}
    public List<MatchOption> Candidates{get;set;}=[];
    public MatchOption? Pinned{get;set;}
    public DateTime Checked{get;set;}
    public FetchIssue Issue{get;set;}
    public DateTime RetryAt{get;set;}
    public int Failures{get;set;}
    public bool PosterOnly{get;set;}
    public bool RefreshRequested{get;set;}
}
internal sealed record Viewed(double Seconds,double Duration,bool Done,DateTime Last,bool ContinueHidden=false);
internal sealed class Options
{
    public List<Root> Roots{get;set;}=[];
    public bool Online{get;set;}
    public bool HideSpoilers{get;set;}=true;
    public bool HideEpisodeImages{get;set;}
    public int Threshold{get;set;}=90;
    public string[] HomeOrder{get;set;}=[];
    public bool Automatic{get;set;}=true;
    public bool Pause{get;set;}
    public bool PauseWhileGaming{get;set;}=true;
}

// SQLite is included with Windows 11. Keep the video and subtitle files outside the database.
internal sealed class Catalog:IDisposable
{
    const string dll="winsqlite3.dll";
    [DllImport(dll)] static extern int sqlite3_open([MarshalAs(UnmanagedType.LPUTF8Str)]string path,out nint db);
    [DllImport(dll)] static extern int sqlite3_close(nint db);
    [DllImport(dll)] static extern nint sqlite3_errmsg(nint db);
    delegate int ReadRow(nint data,int n,nint values,nint names);
    [DllImport(dll)] static extern int sqlite3_exec(nint db,[MarshalAs(UnmanagedType.LPUTF8Str)]string sql,ReadRow? read,nint data,nint err);
    readonly object gate=new();
    nint db;
    public string Folder{get;}
    readonly Recognition recognition;
    public Asset[] Recognized()=>recognition.Read();
    public Catalog(string player)
    {
        recognition=new(this);
        Folder=Directory.CreateDirectory(Path.Combine(player,"Catalog")).FullName;
        if(sqlite3_open(Path.Combine(Folder,"media.db"),out db)!=0)throw new IOException("SQLite");
        Run("pragma busy_timeout=4000; pragma journal_mode=WAL; create table if not exists items (kind text,key text collate nocase,value text, primary key(kind,key))");
    }
    public void Dispose(){lock(gate){if(db!=0)sqlite3_close(db);db=0;}}
    static string Q(string s)=>"'"+s.Replace("'","''")+"'";
    void Run(string sql,ReadRow? row=null)
    {
        lock(gate)
        {
            if(db==0)throw new ObjectDisposedException("Catalog");
            if(sqlite3_exec(db,sql,row,0,0)!=0)throw new IOException(Marshal.PtrToStringUTF8(sqlite3_errmsg(db)));
        }
    }
    public T? Get<T>(string key)
    {
        string? json=null;
        Run($"select value from items where kind={Q(typeof(T).Name)} and key={Q(key)}",(_,_,v,_)=>{json=Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(v));return 0;});
        return json==null?default:JsonSerializer.Deserialize<T>(json);
    }
    public Dictionary<string,T> All<T>()
    {
        var rows=new List<(string,string)>();
        Run($"select key,value from items where kind={Q(typeof(T).Name)}",(_,_,v,_)=>{
            rows.Add((Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(v))!,Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(v,IntPtr.Size))!));return 0;
        });
        return rows.ToDictionary(k=>k.Item1,k=>JsonSerializer.Deserialize<T>(k.Item2)!,StringComparer.OrdinalIgnoreCase);
    }
    public void Put<T>(string key,T value)=>Run($"insert or replace into items values({Q(typeof(T).Name)},{Q(key)},{Q(JsonSerializer.Serialize(value))})");
    public void Remove<T>(string key)=>Run($"delete from items where kind={Q(typeof(T).Name)} and key={Q(key)}");
    public void Clear<T>()=>Run($"delete from items where kind={Q(typeof(T).Name)}");
    public void Batch(Action action)
    {
        lock(gate)
        {
            Run("begin immediate");
            try{action();Run("commit");}
            catch{Run("rollback");throw;}
        }
    }
    public Options Options=>Get<Options>("main")??new();
    public Work For(string key)=>Get<Work>(key)??new();
    // Back up the live SQLite view, including committed WAL pages, before copying legacy title data.
    internal void BeforeRegrouping()
    {
        lock(gate)
        {
            string file=Path.Combine(Folder,"before-regroup-171.db");
            if(File.Exists(file))return;
            string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                Backup(temp);
                if(!File.Exists(file))File.Move(temp,file);
            }
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
    }
    public void Backup(string to)=>Run("vacuum into "+Q(to));
}

internal static class GameMode
{
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint h,out int pid);
#if PLAYER_CHECK
    public static volatile bool Manual;
#endif
#if PLAYER_CHECK
    internal static bool Fixture;
#endif
    public static bool Busy
    {
        get{
#if PLAYER_CHECK
            if(Manual)return true;
            if(Fixture)return false; // tiny isolated test catalog
#endif
            try{
                GetWindowThreadProcessId(GetForegroundWindow(),out int id);
                if(id==0 || id==Environment.ProcessId)return false;
                using var p=Process.GetProcessById(id);
                return Engine.GameDetect.Kind(p.ProcessName,p.MainModule?.FileName)==Engine.AppKind.Game;
            }catch{return false;}
        }
    }
}

internal sealed class LibraryIndex(Catalog db,Action changed,Func<bool>? playback=null):IDisposable
{
    readonly Dictionary<string,FileSystemWatcher> watchers=new(StringComparer.OrdinalIgnoreCase);
    readonly object watcherLock=new();
    long checkDrives;
    volatile bool watchError;
    readonly System.Collections.Concurrent.ConcurrentDictionary<string,long> pending=new(StringComparer.OrdinalIgnoreCase);
    readonly CancellationTokenSource stop=new();
    readonly SemaphoreSlim serial=new(1);
    readonly Dictionary<string,(long Stamp,long Size,long First)> settling=new(StringComparer.OrdinalIgnoreCase);
    Task? loop;
    long metadataDue;
    public void Fetch()=>metadataDue=0;
    volatile string activeRoot="";
    public volatile string Error="";
    public volatile int Scanned;
    public bool Indexing=>activeRoot!="" || !pending.IsEmpty;
    public bool Pending(string path)=>activeRoot==path || pending.Keys.Any(x=>Inside(x,path));
    readonly System.Collections.Concurrent.ConcurrentDictionary<string,byte> rescans=new(StringComparer.OrdinalIgnoreCase);
    public void Rescan(string path)
    {
        rescans[path]=0;
        pending[path]=0;
    }
    public void Watch(bool refresh=false)
    {
        lock(watcherLock){Sync(true);if(refresh)Refresh();loop??=Task.Run(Poll);}
    }
    void Sync(bool reset)
    {
        if(stop.IsCancellationRequested)return;
        var roots=db.Options.Roots;
        foreach(var path in watchers.Keys.ToArray())
            if(reset||!Directory.Exists(path)||roots.All(r=>r.Path!=path)){watchers[path].Dispose();watchers.Remove(path);}
        foreach(var r in roots)
        {
            if(!db.Options.Automatic)break;
            if(watchers.ContainsKey(r.Path)||!Directory.Exists(r.Path))continue;
            try{
                var w=new FileSystemWatcher(r.Path){IncludeSubdirectories=true,NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite|NotifyFilters.Size};
                void Mark(string file)=>pending[Path.GetDirectoryName(file)??r.Path]=Environment.TickCount64+2000;
                w.Created+=(_,e)=>Mark(e.FullPath);
                w.Changed+=(_,e)=>Mark(e.FullPath);
                w.Deleted+=(_,e)=>Mark(e.FullPath);
                w.Renamed+=(_,e)=>{Mark(e.FullPath);Mark(e.OldFullPath);};
                w.Error+=(_,_)=>watchError=true;
                w.EnableRaisingEvents=true;watchers[r.Path]=w;pending[r.Path]=0;
            }catch(Exception ex){AppLog.Write(db.Folder,ex.Message);}
        }
        checkDrives=Environment.TickCount64+30000;
    }
    public void Refresh(){foreach(var r in db.Options.Roots)pending[r.Path]=0;}
    public void Dispose(){stop.Cancel();lock(watcherLock)foreach(var w in watchers.Values)w.Dispose();}
    bool Busy=>playback?.Invoke()==true||db.Options.PauseWhileGaming&&GameMode.Busy;
    async Task Poll()
    {
        var token=stop.Token;
        while(!token.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(1250,token);
                if((watchError || Environment.TickCount64>=checkDrives) && !Busy)
                    lock(watcherLock){var reset=watchError;watchError=false;Sync(reset);}
                if(pending.IsEmpty && (!db.Options.Online || Environment.TickCount64<metadataDue))continue;
                if(Busy || db.Options.Pause)continue;
                var dirs=pending.Where(x=>x.Value<=Environment.TickCount64).Select(x=>x.Key).ToArray();
                foreach(string dir in dirs)pending.TryRemove(dir,out _);
                if(dirs.Length>0){Error="";Scanned=0;await Scan(dirs,token); changed();}
                if(dirs.Length>0)Fetch();
                if(db.Options.Online && Environment.TickCount64>=metadataDue && !Busy)
                {
                    metadataDue=Environment.TickCount64+60000;
                    if(await Metadata.Next(db,token)){Fetch();changed();}
                }
            }
            catch(OperationCanceledException) when(token.IsCancellationRequested){return;}
            catch(Exception e){if(!token.IsCancellationRequested){Error=e.Message;AppLog.Write(db.Folder,e.Message);changed();}}
        }
    }
    internal async Task Exclusive(Action change)
    {
        await serial.WaitAsync();
        try{await Task.Run(change);}
        finally{serial.Release();}
    }
    public async Task Scan(string[] dirs,CancellationToken token)
    {
        await serial.WaitAsync(token);
        try
        {
            var prior=db.All<Asset>();
            var history=new ProgressStore(Path.GetDirectoryName(db.Folder)!).Read().DistinctBy(m=>m.Path,StringComparer.OrdinalIgnoreCase).ToDictionary(m=>m.Path,StringComparer.OrdinalIgnoreCase);
            var byDir=prior.Keys.ToLookup(p=>Path.GetDirectoryName(p.Split('|')[0]),StringComparer.OrdinalIgnoreCase);
            var archives=prior.Keys.Where(k=>k.Contains('|')).ToLookup(k=>k.Split('|')[0],StringComparer.OrdinalIgnoreCase);
            foreach(var dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var roots=db.Options.Roots.OrderByDescending(r=>r.Path.Length).ToArray();
                var root=roots.FirstOrDefault(r=>Inside(dir,r.Path));
                if(root==null)continue;
                if(!Directory.Exists(root.Path)){pending[root.Path]=Environment.TickCount64+20000;continue;}
                activeRoot=root.Path;
                bool verify=rescans.TryRemove(dir,out _);
                var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var stack=new Stack<string>();stack.Push(dir);
                int count=0;
                while(stack.TryPop(out var current))
                {
                    token.ThrowIfCancellationRequested();
                    if(!Directory.Exists(current) || roots.FirstOrDefault(x=>Inside(current,x.Path))!=root)continue;
                    var di=new DirectoryInfo(current);
                    if(di.Attributes.HasFlag(FileAttributes.ReparsePoint))continue;
                    // Directory stamps skip unchanged branches' file lists. File changes trigger a targeted pass.
                    long stamp=di.LastWriteTimeUtc.Ticks;
                    foreach(var child in di.EnumerateDirectories("*",Safe))stack.Push(child.FullName);
                    // Writing an existing download does not necessarily change its folder timestamp.
                    // Verify empty catalog branches and explicit rescans, still skipping unchanged files.
                    if(!verify && byDir.Contains(current) && !current.Equals(dir,StringComparison.OrdinalIgnoreCase) && db.Get<long>(current)==stamp)
                    {
                        foreach(var a in byDir[current])seen.Add(a);
                        continue;
                    }
                    bool unsettled=false;
                    foreach(var f in di.EnumerateFiles("*",Safe))
                    {
                        token.ThrowIfCancellationRequested();
                        string ext=f.Extension.ToLowerInvariant();
                        bool sub=LocalFiles.Sub.Contains(ext);
                        if(!sub && (root.Kind=="subs" || !LocalFiles.Video.TakeWhile(x=>x!=".mka").Contains(ext)))continue;
                        if(ext==".zip" && root.Kind!="subs")continue;
                        if(f.Length==0){unsettled=true;continue;}
                        seen.Add(f.FullName);
                        if(ext==".zip" && archives[f.FullName].FirstOrDefault() is {} z && prior[z].Stamp==f.LastWriteTimeUtc.Ticks && prior[z].Size==f.Length)
                        {seen.UnionWith(archives[f.FullName]);continue;}
                        if(prior.TryGetValue(f.FullName,out var old)&&old.Stamp==f.LastWriteTimeUtc.Ticks && old.Size==f.Length && old.Root==root.Path)continue;
                        if(++count%8==0){await Task.Delay(40,token);if(Busy){if(verify)Rescan(dir);Refresh();return;}}
                        if(!Ready(f)){unsettled=true;pending[current]=Environment.TickCount64+2100;continue;}
                        try{
                            string kind=sub?"subs":root.Kind;
                            var name=MediaName.Parse(f.FullName,kind);
                            if(kind=="auto")kind=name.Episode==0?"movies":"series";
                            if(sub && name.Lang=="")name=name with{Lang=Language(f)};
                            // Read media streams only for new or changed files.
                            var item=new Asset(f.FullName,root.Path,kind,f.LastWriteTimeUtc.Ticks,f.Length,old?.Added??DateTime.UtcNow,name);
                            if(ext==".zip")
                            {
                                using var zip=System.IO.Compression.ZipFile.OpenRead(f.FullName);
                                foreach(var entry in zip.Entries.Where(e=>e.Length is >0 and <= 8_388_608 && Path.GetExtension(e.Name).ToLowerInvariant() is ".srt" or ".ass" or ".ssa" or ".vtt").Take(1000))
                                {
                                    string key=f.FullName+"|"+entry.FullName;
                                    var parsed=MediaName.Parse(Path.Combine(current,entry.Name),"subs");
                                    db.Put(key,item with{Path=key,Name=parsed});seen.Add(key);
                                }
                                continue;
                            }
                            if(!sub)
                            {
                                item=Probe(item);
                                if(old==null && db.Get<Viewed>(item.Path)==null && history.TryGetValue(item.Path,out var saved) && saved.Stamp==item.Stamp)
                                    db.Put(item.Path,new Viewed(saved.Position,saved.Duration,false,saved.Updated));
                            }
                            db.Put(f.FullName,item);
                            if(++Scanned%32==0)changed();
                        }catch(Exception e){unsettled=true;Error=e.Message;AppLog.Write(db.Folder,e.Message);}
                    }
                    if(!unsettled)db.Put(current,stamp);
                    else db.Remove<long>(current);
                }
                if(Directory.Exists(root.Path))foreach(var file in prior.Values.Where(x=>x.Root==root.Path&&Inside(x.Path,dir)&&!seen.Contains(x.Path)&&!File.Exists(x.Path)))
                    db.Remove<Asset>(file.Path); // views and corrections are deliberately independent
            }
        }finally{activeRoot="";serial.Release();}
    }
    static readonly EnumerationOptions Safe=new(){IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.System};
    static bool Inside(string file,string root)=>file.Equals(root,StringComparison.OrdinalIgnoreCase)||file.StartsWith(Path.TrimEndingDirectorySeparator(root)+"\\",StringComparison.OrdinalIgnoreCase);
    bool Ready(FileInfo f)
    {
        if(f.Length==0)return false;
        long now=Environment.TickCount64;
        if(!settling.TryGetValue(f.FullName,out var old)||old.Size!=f.Length||old.Stamp!=f.LastWriteTimeUtc.Ticks)
        {settling[f.FullName]=(f.LastWriteTimeUtc.Ticks,f.Length,now);return false;}
        if(now-old.First<1800)return false;
        try{using var input=f.Open(FileMode.Open,FileAccess.Read,FileShare.Read);settling.Remove(f.FullName);return true;}catch(IOException){return false;}
    }
    static string Language(FileInfo f)
    {
        if(f.Extension.ToLowerInvariant() is not (".srt" or ".vtt" or ".ass" or ".ssa"))return "";
        using var reader=f.OpenText();char[] buf=new char[16384];int n=reader.ReadBlock(buf,0,buf.Length);
        return buf.Take(n).Count(c=>c is >= '\u0600' and <= '\u06ff')>=4?"ar":"";
    }
    static unsafe Asset Probe(Asset item)
    {
        AVFormatContext* fmt=null;
        try
        {
            ClipTranscoder.Load(AppContext.BaseDirectory);
            if(ClipTranscoder.OpenInput(&fmt,item.Path)<0 || ClipTranscoder.ReadStreams(fmt)<0)return item;
            List<string> audio=[],subs=[];
            for(int i=0;i<fmt->nb_streams;i++)
            {
                var s=fmt->streams[i];var p=s->codecpar;
                var lang=ffmpeg.av_dict_get(s->metadata,"language",null,0);
                string value=lang==null?"":Marshal.PtrToStringUTF8((nint)lang->value)??"";
                string codec=ffmpeg.avcodec_get_name(p->codec_id);
                if(p->codec_type==AVMediaType.AVMEDIA_TYPE_AUDIO)audio.Add(value+" "+codec);
                if(p->codec_type==AVMediaType.AVMEDIA_TYPE_SUBTITLE)subs.Add(value+" "+codec);
                if(p->codec_type==AVMediaType.AVMEDIA_TYPE_VIDEO && item.Height==0)
                {
                    var pixel=ffmpeg.av_pix_fmt_desc_get((AVPixelFormat)p->format);
                    item=item with{Height=p->height,Codec=codec,
                        BitDepth=pixel==null?p->bits_per_raw_sample:pixel->comp[0].depth,
                        Hdr=p->color_trc switch{AVColorTransferCharacteristic.AVCOL_TRC_SMPTE2084=>"HDR · PQ",
                            AVColorTransferCharacteristic.AVCOL_TRC_ARIB_STD_B67=>"HDR · HLG",_=>""}};
                }
            }
            return item with{Audio=string.Join(" · ",audio),Embedded=string.Join(" · ",subs),Seconds=Math.Max(0,fmt->duration/(double)ffmpeg.AV_TIME_BASE)};
        }catch{return item;}
        finally{if(fmt!=null)ffmpeg.avformat_close_input(&fmt);}
    }
}
