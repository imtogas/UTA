using System.Globalization;
using System.Runtime.InteropServices;
using System.Collections.Concurrent;

namespace UTA.Player;

// One owner thread for the native handle. WPF can pump HWND messages during VO startup and shutdown.
internal sealed class Mpv : IDisposable
{
    const string Lib = "libmpv-2.dll";
    [DllImport(Lib)] static extern nint mpv_create();
    [DllImport(Lib)] static extern int mpv_initialize(nint h);
    [DllImport(Lib)] static extern void mpv_terminate_destroy(nint h);
    [DllImport(Lib)] static extern nint mpv_error_string(int status);
    [DllImport(Lib)] static extern void mpv_free(nint p);
    [DllImport(Lib)] static extern int mpv_command(nint h, nint[] args);
    [DllImport(Lib)] static extern int mpv_request_log_messages(nint h, [MarshalAs(UnmanagedType.LPUTF8Str)] string level);
    [DllImport(Lib)] static extern nint mpv_wait_event(nint h, double seconds);
    [DllImport(Lib)] static extern nint mpv_get_property_string(nint h, [MarshalAs(UnmanagedType.LPUTF8Str)] string key);
    [DllImport(Lib)] static extern int mpv_set_property_string(nint h, [MarshalAs(UnmanagedType.LPUTF8Str)] string key, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(Lib)] static extern int mpv_set_option_string(nint h, [MarshalAs(UnmanagedType.LPUTF8Str)] string key, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [StructLayout(LayoutKind.Sequential)]
    readonly struct Event { public readonly int Id, Error; public readonly ulong User; public readonly nint Data; }
    static string Str(nint p) => Marshal.PtrToStringUTF8(p) ?? "";
    readonly nint handle;
    public Mpv(nint parent, string config, bool silent)
    {
        handle = mpv_create();
        if (handle == 0) throw new InvalidOperationException("mpv_create");
        try
        {
            mpv_request_log_messages(handle, "error");
            void Opt(string name, string value) => Check(mpv_set_option_string(handle, name, value), name);
            // Give local disks enough lead time for read latency without raising mpv's byte limit.
            Opt("demuxer-readahead-secs","10");
            Opt("config-dir", config);
            Opt("config", "yes"); // config-dir confines automatic config and Lua discovery to this player
            Opt("gpu-shader-cache-dir", Path.Combine(config, "cache"));
            Opt("watch-later-directory", Path.Combine(config, "watch_later"));
            Opt("hwdec", "auto-safe");
            Opt("slang", "ara,ar,eng,en");
            Opt("sub-file-paths", "sub;subs;Subs;Subtitles;subtitles");
            Opt("sub-auto", "fuzzy");
            Opt("sub-ass-override", "scale");
            Opt("input-default-bindings", "yes");
            Opt("load-scripts", "yes");
            Opt("screenshot-directory", Path.Combine(config, "Screenshots"));
            Opt("screenshot-template", "UTA-%F-%n");
            // These belong to the host. A user profile cannot detach the surface or capture global keys.
            Opt("wid", parent.ToString());
            Opt("vo", "gpu-next");
            Opt("gpu-api", "d3d11");
            Opt("gpu-context", "d3d11");
            Opt("osc", "no");
            Opt("input-vo-keyboard", "no");
            Opt("input-media-keys", "no");
            Opt("idle", "yes");
            Opt("terminal", "no");
            Opt("save-position-on-quit", "no");
            Opt("ytdl", "no");
            if (silent) {
#if PLAYER_CHECK
                if(Environment.GetEnvironmentVariable("UTA_LOCAL_TEST")==null)
#endif
                    Opt("ao", "null");
                Opt("mute", "yes");
            }
            Check(mpv_initialize(handle), "mpv_initialize");
        }
        catch { Dispose(); throw; }
    }

    public void Dispose() => mpv_terminate_destroy(handle);
    static void Check(int result, string name)
    {
        if (result < 0) throw new InvalidOperationException(name + " · " + Str(mpv_error_string(result)));
    }
    public string Get(string key)
    {
        var p = mpv_get_property_string(handle, key);
        if (p == 0) return "";
        try { return Str(p); } finally { mpv_free(p); }
    }
    public int Int(string key) => int.TryParse(Get(key), out int n) ? n : -1;
    public double Number(string key) => double.TryParse(Get(key), CultureInfo.InvariantCulture, out double n) && double.IsFinite(n) ? n : 0;
    public static string F(double d) => d.ToString("0.####", CultureInfo.InvariantCulture);
    public void Set(string key, string value) => Check(mpv_set_property_string(handle,key,value), key);
    public void Command(params string[] args)
    {
        var pointers = new nint[args.Length + 1];
        try
        {
            for (int i=0; i<args.Length; i++) pointers[i]=Marshal.StringToCoTaskMemUTF8(args[i]);
            Check(mpv_command(handle,pointers), args[0]);
        }
        finally { foreach (var p in pointers) if (p != 0) Marshal.FreeCoTaskMem(p); }
    }

    public void Events(Action<int,int> deliver, Action<string,string> error)
    {
        for (int i=0; i<128; i++)
        {
            var e = Marshal.PtrToStructure<Event>(mpv_wait_event(handle,0));
            if (e.Id == 0) break;
            if (e.Id == 2)
            {
                string line = Str(Marshal.ReadIntPtr(e.Data, 2*IntPtr.Size)).Trim();
                if (line.Length > 0) error(Str(Marshal.ReadIntPtr(e.Data)),line);
            }
            else deliver(e.Id, e.Id == 7 ? Marshal.ReadInt32(e.Data) : 0);
        }
    }
}

internal record Track(int Id, string Label,string Title="",int Stream=-1,string External="",double Start=-1);
internal record Details(Track[] Audio, Track[] Subs, Track[] Chapters, string[] Paths, string Info,int Dropped=0);
internal record Playback(string Path, int Index, double Time, double Duration, bool Paused, bool Muted,
    double Volume, double Speed, int Audio, int Sub, int Secondary, int Chapter, double AudioDelay, double SubDelay, double SubScale, double SubPos, double Zoom, string Aspect, Details? Details);

internal sealed class PlayerSession(nint hwnd, string config, bool silent, Action<Playback> show, Action<string> error, Action end,Action<string,double,double,bool>? record=null)
{
    readonly BlockingCollection<Action<Mpv>> work = new();
    readonly ProgressStore progress = new(config);
    string[] playlist=[];
    readonly TrackStore selections = new(config);
    bool resume=true;
    public void Resume(bool enabled)=>Send(_=>resume=enabled);
    TrackSelection? selection;
    public void AlignLine(string path,int id,double start)=>Send(m=>{
        if(!loaded||selection==null||current!=path||m.Int("sid")!=id)return;
        if(!double.TryParse(m.Get("time-pos"),CultureInfo.InvariantCulture,out var time)||!double.IsFinite(time))return;
        string delay=Mpv.F(time-start);
        m.Set("file-local-options/sub-delay",delay);
        selection.Options["sub-delay"]=delay;
        selections.Save(selection);
    });
    public void TrackOption(string key,string value) => Send(m=>{
        if (!loaded || selection==null) return;
        if (key=="sid" && value!="no" && m.Get("secondary-sid")==value)
            m.Set("file-local-options/secondary-sid","no");
        if (key=="secondary-sid" && value!="no" && m.Get("sid")==value) return;
        m.Set("file-local-options/"+key,value);
        selection.Options[key]=value;
        if (key is "sid" or "secondary-sid")
        {
            selection.Options["sid"]=m.Int("sid")>0 ? m.Get("sid") : "no";
            selection.Options["secondary-sid"]=m.Int("secondary-sid")>0 ? m.Get("secondary-sid") : "no";
        }
        selections.Save(selection);
        if(key is "aid" or "sid")playing?.RememberTrack(m,current,key,value);
    });
    public void AddSubtitle(string path, bool select=true) => Send(m=>{
        if(!loaded || selection==null)return;
        m.Command("sub-add",path,select?"select":"auto");
        if(select && m.Int("sid")>0)playing?.RememberTrack(m,current,"sid",m.Get("sid"));
        if(!selection.External.Contains(path) && !path.StartsWith(Path.GetTempPath(),StringComparison.OrdinalIgnoreCase))
        {
            selection.External.Add(path);
            if(select && m.Int("sid")>0) selection.Options["sid"]=m.Get("sid");
            selections.Save(selection);
        }
    });
    volatile bool closing;
    bool refresh = true, loaded;
    long lastDetails, lastSave, progressAt, lastDiagnostic;
    double priorTime;
    void MonitorProgress(Mpv m,long now,bool paused)
    {
        if(!loaded||paused||time<=0||time!=priorTime)progressAt=now;
        else if(now-progressAt>=750 && now-lastDiagnostic>10000 && m.Get("seeking")!="yes")
        {
            lastDiagnostic=now;
            AppLog.Write(config,$"Playback stalled {now-progressAt}ms cache={m.Get("demuxer-cache-duration")}s buffering={m.Get("paused-for-cache")} hw={m.Get("hwdec-current")} drops={m.Int("frame-drop-count")} avsync={m.Get("avsync")}");
        }
        priorTime=time;
    }
    string current = "";
    double time, duration;
    public Task? Worker { get; private set; }
    public void Start() => Worker = Task.Run(Run);
    public void Stop() { closing = true; work.CompleteAdding(); }
    public void Send(Action<Mpv> action)
    {
        if(closing)return;
        try{work.Add(action);}
        catch(InvalidOperationException)when(closing){}
    }
    public void Cmd(params string[] args) => Send(m => m.Command(args));
    public void Set(string name, string value) => Send(m => m.Set(name,value));
    Library.QueuePlan? plan,playing;
    readonly List<string> scratch=[];
    string[]? defaults;
    public void Open(string[] paths, bool append,Library.QueuePlan? queue=null)
    {
        if (paths.Length == 0) return;
        Send(m =>
        {
            bool add = append && m.Int("playlist-count") > 0 && m.Get("idle-active") != "yes";
            if (!add)
            {
                Save(); m.Set("pause","no");
                if(queue!=null||plan!=null)
                {
                    defaults??=[m.Get("sub-auto"),m.Get("slang"),m.Get("alang")];
                    m.Set("sub-auto",queue==null?defaults[0]:"no");
                    m.Set("slang",queue?.SubtitlePriority??defaults[1]);
                    m.Set("alang",queue?.AudioPriority is {Length:>0} lang?lang:defaults[2]);
                }
                plan=queue;
            }
            int first=add?0:queue?.Start??0;
            foreach (string file in paths.Skip(first))
            {
                m.Command("loadfile", file, add ? "append" : "replace");
                add = true;
            }
            for(int i=first-1;i>=0;i--)
            {
                m.Command("loadfile",paths[i],"append");
                m.Command("playlist-move",(paths.Length-i-1).ToString(),"0");
            }
        });
    }
    double lastPosition=double.NegativeInfinity;
    void Save()
    {
        if(!loaded||duration<=0||time<=0||Math.Abs(time-lastPosition)<.05)return;
        lastPosition=time;
        progress.Mark(current,time,duration);
        Record(false);
    }
    void Record(bool complete)
    {
        if(playing?.Files.ContainsKey(current)==true)playing.Save(current,complete?duration:time,duration,complete);
        else record?.Invoke(current,complete?duration:time,duration,complete);
    }
    void Run()
    {
        try
        {
            using var m = new Mpv(hwnd,config,silent);
            long handoffUntil=0;
            var diagnostics=new SeekDiagnostics();
            while (!closing)
            {
                // Pick up FILE_LOADED quickly during an episode handoff, without polling faster at idle.
                bool handoff=!loaded && Environment.TickCount64<handoffUntil;
                if (work.TryTake(out var cmd, handoff ? 24 : loaded ? 120 : 200))
                {
                    try { cmd(m); refresh = true; }
                    catch (Exception ex) { error(ex.Message); }
                }
                m.Events((id,reason) =>
                {
                    switch (id)
                    {
                        case 20: diagnostics.Seek(Environment.TickCount64);break;
                        case 21: diagnostics.Restart();refresh=true;break;
                        case 1: closing = true; end(); break;
                        case 7: // END_FILE, use the old path even if mpv has already advanced
                            diagnostics=new SeekDiagnostics();
                            if (reason == 0 && loaded) { progress.Clear(current); Record(true); }
                            else if (reason == 4) error("mpv · " + Path.GetFileName(current) + " · playback error");
                            else Save();
                            if(playlist.Length>1)handoffUntil=Environment.TickCount64+1200;
                            loaded = false;
                            refresh = true;
                            break;
                        case 8: // FILE_LOADED
                            loaded = true;
                            current = m.Get("path");
                            lastPosition=double.NegativeInfinity;
                            selection=selections.Load(current);
                            playing=plan;
                            try{playing?.Tracks(m,current,scratch,selection);}catch(Exception ex){error(ex.Message);}
                            foreach(string ext in selection.External.Where(File.Exists))
                            {
                                if(Enumerable.Range(0,Math.Max(0,m.Int("track-list/count"))).Any(i=>
                                    string.Equals(m.Get($"track-list/{i}/external-filename"),ext,StringComparison.OrdinalIgnoreCase)))continue;
                                try { m.Command("sub-add",ext,"auto"); } catch(InvalidOperationException ex){ error(ex.Message); }
                            }
                            try{playing?.RestoreTracks(m,current,selection);}catch(Exception ex){AppLog.Write(config,ex.Message);}
                            // Primary before secondary, even if the user chose the secondary track first.
                            foreach(string key in new[]{"audio-delay","sub-delay","secondary-sub-delay","aid","sid","secondary-sid"})
                            {
                                if(!selection.Options.TryGetValue(key,out string? value))continue;
                                if(key=="secondary-sid" && value==m.Get("sid"))continue;
                                if(key is "sid" or "secondary-sid" && value!="no" && !Enumerable.Range(0,Math.Max(0,m.Int("track-list/count")))
                                    .Any(i=>m.Get($"track-list/{i}/type")=="sub" && m.Get($"track-list/{i}/id")==value))continue;
                                try { m.Set("file-local-options/"+key,value); } catch(InvalidOperationException ex){error(ex.Message);}
                            }
                            duration = m.Number("duration");
                            time = progress.Resume(current,duration);
                            if(playing?.Files.TryGetValue(current,out var asset)==true && File.GetLastWriteTimeUtc(current).Ticks==asset.Stamp
                                && playing.Db.Get<Library.Viewed>(current) is {} mark)
                                time=mark.Done||mark.Seconds>=duration-.5?0:mark.Seconds;
                            if (!resume)time=0;
                            if (time > 0) m.Command("seek",Mpv.F(time),"absolute+exact");
                            refresh = true;
                            break;
                        case 17: case 18: refresh = true; break;
                    }
                }, (source,message)=>{
                    if(!diagnostics.Defer(message,Environment.TickCount64)){error(message);return;}
                    if(diagnostics.Count==1)AppLog.Write(config,$"Seek [{source}] at {m.Get("time-pos")} hw={m.Get("hwdec-current")} {message}");
                });
                if (closing) break;
                if(diagnostics.Pending){
                    var outcome=diagnostics.Poll(Environment.TickCount64,m.Get("seeking")!="yes"&&m.Get("vo-configured")=="yes",m.Number("time-pos"));
                    if(outcome!=null){
                        AppLog.Write(config,$"Seek decoder messages: {outcome.Value.Count}, resumed={outcome.Value.Recovered}");
                        if(!outcome.Value.Recovered)error(outcome.Value.Message);
                    }
                }
                long now = Environment.TickCount64;
                if (!loaded && (!refresh || m.Get("idle-active")!="yes")) continue;
                bool full = refresh || Inspecting && now-lastDetails > 1100;
                if(!full && loaded && now-lastDetails>1100 && WatchDrops)
                {
                    lastDetails=now;
                    var drops=Math.Max(0,m.Int("frame-drop-count"));
                    if(drops!=lastDrops)full=true;
                }
                if (full) lastDetails = now;
                refresh = false;
                if (loaded)
                {
                    time = m.Number("time-pos");
                    duration = m.Number("duration");
                    if (now-lastSave > 4500 && m.Get("seeking") != "yes") { Save(); lastSave = now; }
                }
                bool paused=m.Get("pause")=="yes";
                MonitorProgress(m,now,paused);
                show(new(loaded ? current : "",m.Int("playlist-pos"), loaded ? time : 0,loaded ? duration : 0,
                    paused,m.Get("mute")=="yes",m.Number("volume"),m.Number("speed"),
                    m.Int("aid"),m.Int("sid"),m.Int("secondary-sid"),m.Int("chapter"),m.Number("audio-delay"),m.Number("sub-delay"),
                    m.Number("sub-scale"),m.Number("sub-pos"),m.Number("video-zoom"),m.Get("video-aspect-override"),
                    full ? ReadDetails(m, now) : null));
            }
            Save();
        }
        catch (Exception ex) { error(ex.Message); }
        finally{foreach(string f in scratch)try{File.Delete(f);}catch(IOException){}}
    }

    public volatile bool Inspecting,WatchDrops;
    int lastDrops;
    long lastPlaylist;
    Details ReadDetails(Mpv m,long now)
    {
        List<Track> audio=[], subs=[], chapters=[];
        for (int i=0,n=m.Int("track-list/count");i<n;i++)
        {
            string prefix = $"track-list/{i}/", type = m.Get(prefix+"type");
            if (type is not ("audio" or "sub")) continue;
            int id=m.Int(prefix+"id");
            string label=string.Join(" · ", new[]{m.Get(prefix+"lang"),m.Get(prefix+"title"),Path.GetFileName(m.Get(prefix+"external-filename")),m.Get(prefix+"codec")}.Where(s=>s!="").Distinct());
            if(type=="audio")audio.Add(new(id,$"{id}   {label}"));
            else subs.Add(new(id,$"{id}   {label}",Stream:m.Int(prefix+"ff-index"),External:m.Get(prefix+"external-filename")));
        }
        for (int i=0,n=m.Int("chapter-list/count");i<n;i++)
        {
            var title=m.Get($"chapter-list/{i}/title");
            chapters.Add(new(i,$"{i+1}   {title}",title,Start:m.Number($"chapter-list/{i}/time")));
        }
        int count=Math.Max(0,m.Int("playlist-count"));
        if(playlist.Length!=count || Inspecting && now-lastPlaylist>5000 || (loaded && m.Int("playlist-pos") is int pos && pos>=0 && pos<count && playlist[pos]!=current))
        {
            lastPlaylist=now;
            playlist=Enumerable.Range(0,count).Select(i=>m.Get($"playlist/{i}/filename")).ToArray();
        }
        var paths=playlist;
        string trc=m.Get("video-params/gamma"),target=m.Get("video-target-params/gamma");
        static string Range(string gamma)=>gamma switch { "pq" or "hlg"=>"HDR", "" or "auto" or "linear"=>"Unknown",_=>"SDR" };
        string shaders = string.Join("\n",m.Get("glsl-shaders").Split(';',StringSplitOptions.RemoveEmptyEntries).Select(Path.GetFileName));
        string info = $"{m.Get("width")} × {m.Get("height")}   ·   {m.Number("container-fps"):0.##} FPS\n" +
            $"Video   {m.Get("video-format")}    ·    Audio   {m.Get("audio-codec-name")}\nHW   {m.Get("hwdec-current")}\n" +
            $"Source   {Range(trc)}   ·   {trc}   {m.Get("video-params/primaries")}\nOutput   {Range(target)}   ·   {target}    {m.Get("current-vo")}\n" +
            $"Tone mapping   {m.Get("tone-mapping")}\n" +
            $"Dropped   {m.Get("frame-drop-count")}   ·   Decoder   {m.Get("decoder-frame-drop-count")}\n" +
            $"Display   {m.Number("display-fps"):0.##} Hz\n\nGLSL\n{(shaders==""?"—":shaders)}\n\n{m.Get("mpv-version")}";
        lastDrops=Math.Max(0,m.Int("frame-drop-count"));
        return new(audio.ToArray(), subs.ToArray(), chapters.ToArray(), paths, info,lastDrops);
    }
}
