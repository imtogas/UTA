using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using UTA.Ui;
using Forms = System.Windows.Forms;

namespace UTA.Player;

// An ordered list can also be supplied by the future library, without a dependency on its catalog.
public sealed record PlayRequest(string[] Files, string Category = "general", bool Append = false);

public partial class PlayerWindow : Window
{
    PlayerPrefs prefs;
    readonly string folder;
    string Preferences => Path.Combine(folder,"preferences.json");
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(200)};
    long moved,noticeUntil;
    System.Drawing.Point pointer;
    PlayerSession? engine;
    readonly VideoSurface surface=new(){ BackColor=System.Drawing.Color.Black, AllowDrop=true, TabStop=false };
    Playback? state;
    Details? details;
    string category="general", pane="";
    bool mini, full, dragging, syncing, ending, closed, opening;
    Rect restore;
    WindowState prior;
    bool priorTop;
    System.Drawing.Point? dragStart;
    double savedLeft, savedTop;
    Slider volume=null!;
    PhIcon play=null!, speaker=null!;
    Button speed=null!;
    Mark? recent;
    readonly bool check;
    readonly HashSet<string> customKeys=new(StringComparer.Ordinal);
    internal static int Run(string[] args)
    {
        var app = new Application();
#pragma warning disable WPF0001
        app.ThemeMode=ThemeMode.Dark;
#pragma warning restore WPF0001
        var window = new PlayerWindow(args);
        // Automatic ToolTips are created outside the visual tree in the player process.
        app.Resources[typeof(ToolTip)]=window.FindResource("GlassTip");
        if(args.Length==0 && window.prefs.StartInTray)
        {
            // Do not create an invisible HWND and then reparent the native video host on restore.
            app.MainWindow=window;
            app.Startup+=(_,_)=>{window.ListenHome();window.StartWorkspace();};
            return app.Run();
        }
        return app.Run(window);
    }
    internal PlayerWindow(string[] args)
    {
#if PLAYER_CHECK
        check=args.FirstOrDefault()=="--check-player";
#else
        check=false;
#endif
        folder=check ? Path.Combine(Settings.SettingsStore.LocalDataDir,"QA",Guid.NewGuid().ToString("N")) : LocalFiles.Root;
        foreach(string d in new[]{"scripts","script-opts","shaders","Screenshots"})
            Directory.CreateDirectory(Path.Combine(folder,d));
        prefs=LocalFiles.Read<PlayerPrefs>(Preferences);
        InitializeComponent();
        WireChrome();
        Deactivated+=(_,_)=>DismissOverlays();
        SizeChanged+=(_,_)=>DismissOverlays();
        LocationChanged+=(_,_)=>DismissOverlays();
        RefreshTheme();
        Landing.IsVisibleChanged+=(_,_)=>{if(Landing.IsVisible)Reveal(Welcome);};
        Title=AppInfo.Name+" Player";
        if(check){ ShowActivated=false; ShowInTaskbar=false; WindowStartupLocation=WindowStartupLocation.Manual; Left=100; Top=100; Opacity=0; IsHitTestVisible=false; }
        // Playback overlays leave the native surface untouched. In mini mode the
        // viewport clips the inline bars without resizing MPV as controls disappear.
        var viewport=new Forms.Panel { BackColor=System.Drawing.Color.Black,TabStop=false };
        viewport.Controls.Add(surface);
        Host.Child=viewport;
        void FitVideo()
        {
            if(!Host.IsVisible || viewport.ClientSize.IsEmpty)return;
            if(Credits.Visibility==Visibility.Visible)
            {
                surface.SetBounds(0,0,viewport.ClientSize.Width,viewport.ClientSize.Height);
                return;
            }
            var scale=VisualTreeHelper.GetDpi(Shell).DpiScaleY;
            int top=(int)Math.Round(Host.TranslatePoint(new Point(),Shell).Y*scale);
            int height=(int)Math.Round(Shell.ActualHeight*scale);
            if(height>0)surface.SetBounds(0,-top,viewport.ClientSize.Width,height);
        }
        viewport.ClientSizeChanged+=(_,_)=>FitVideo();
        Host.SizeChanged+=(_,_)=>FitVideo();
        Screen.SizeChanged+=(_,_)=>{if(Credits.Visibility==Visibility.Visible)FitCredits();};
        Host.IsVisibleChanged+=(_,_)=>FitVideo();
        Shell.SizeChanged+=(_,_)=>FitVideo();
        surface.DragEnter+=(_,e)=>{ if(e.Data?.GetDataPresent(Forms.DataFormats.FileDrop)==true)e.Effect=Forms.DragDropEffects.Copy; };
        surface.DragDrop+=(_,e)=>{ if(e.Data?.GetData(Forms.DataFormats.FileDrop) is string[] files) Files(files); };
        PreviewMouseDown+=(_,e)=>{
            if(e.ChangedButton is not (MouseButton.XButton1 or MouseButton.XButton2))return;
            e.Handled=true;
            Browse(e.ChangedButton==MouseButton.XButton2);
        };
        surface.BrowseRequested=forward=>Post(()=>Browse(forward));
        surface.MouseDown+=(_,e)=>{
            Wake();
            if(e.Button==Forms.MouseButtons.Right)Switch("view");
            if(e.Button==Forms.MouseButtons.Left)holdSpeed.NewMousePress();
            if(mini && e.Button==Forms.MouseButtons.Left){dragStart=Forms.Cursor.Position;savedLeft=Left;savedTop=Top;}
            else if(!mini && e.Button==Forms.MouseButtons.Left)ArmMouseHold();
        };
        surface.MouseUp+=(_,e)=>{
            if(e.Button==Forms.MouseButtons.Left)ReleaseMouseHold();
        };
        surface.MouseLeave+=(_,_)=>ReleaseMouseHold();
        surface.MouseMove+=(_,e)=>{
            if(!mini || e.Button!=Forms.MouseButtons.Left || dragStart is not { } start)return;
            var cursor=Forms.Cursor.Position;
            var dpi=VisualTreeHelper.GetDpi(this);
            Left=savedLeft+(cursor.X-start.X)/dpi.DpiScaleX;
            Top=savedTop+(cursor.Y-start.Y)/dpi.DpiScaleY;
        };
        var click=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(Forms.SystemInformation.DoubleClickTime)};
        click.Tick+=(_,_)=>{click.Stop();if(VideoActive&&!ending)Toggle();};
        surface.MouseDoubleClick+=(_,e)=>{if(e.Button==Forms.MouseButtons.Left){EndHoldSpeed();click.Stop();if(VideoActive)Full();}};
        surface.MouseWheel+=(_,e)=>AdjustVolume(Math.Sign(e.Delta)*4);
        surface.MouseClick+=(_,e)=>{
            if(e.Button!=Forms.MouseButtons.Left||e.Clicks>1||!VideoActive)return;
            if(holdSpeed.MousePressConsumed)return;
            if(mini&&(Math.Abs(savedLeft-Left)+Math.Abs(savedTop-Top)>=4))return;
            click.Stop();click.Start();
        };
        Deactivated+=(_,_)=>{click.Stop();EndHoldSpeed();surface.HidePointer(false);};
        Host.GotKeyboardFocus+=(_,_)=>Keyboard.Focus(Shell);
        Shell.Focusable=true;
        ConfigureSeek();
        ConfigureQuickPlayback();
        pictureSave.Tick+=(_,_)=>FlushPicture();
        SetupWorkspaceLifecycle();
        if(CanUpdate)SetupReleaseUpdates();
        else Closed+=(_,_)=>updateStop.Cancel();
        Stage.SizeChanged+=(_,_)=>Side.Width=Math.Clamp(Stage.ActualWidth*.36,286,365);
        timer.Tick+=(_,_)=>Tick();
        ContentRendered+=(_,_)=>{if(hub?.IsVisible==true)Reveal(hub);else if(!videoActive)Reveal(Landing);};
        Loaded+=Ready;
        void Ready(object sender,RoutedEventArgs e)
        {
            Loaded-=Ready;
            Headers();
            Wake();
            timer.Start();
#if PLAYER_CHECK
            if(check){if(args.Contains("--cadence"))CheckCadence();else if(args.Contains("--polish"))CheckPolish();else if(args.Contains("--isolation"))WaitForIsolationCheck();else if(args.Contains("--beta3"))CheckBeta3();else if(args.Contains("--library"))LibraryCheck(args);else RunCheck();return;}
#endif
            // The first Loaded can run after Show() returns. The hidden workspace is already initialized.
            if(homeWatch!=null)return;
            if(args.Length==0 || args[0]=="--workspace-home")
            {
                ListenHome();
                if(args.Length==0)StartWorkspace();
                else EnsureHub().Open("home");
            }
            else
            {
                ListenHome(standalone:true);
                if(File.Exists(Path.Combine(folder,"Catalog","media.db")))EnsureHub();
                if(args[0]=="--library")OpenLibrary();
                else Files(args);
            }
        }
        Activated+=(_,_)=>Wake();
        AppLog.Write(folder,"UTA Player "+AppInfo.Version);
    }
    string L(string ar,string en)=>prefs.Arabic?ar:en;
    static string Clock(double s) => TimeSpan.FromSeconds(Math.Max(0,s)).ToString(s>=3600?@"h\:mm\:ss":@"mm\:ss");
    void Post(Action f){ if(!Dispatcher.HasShutdownStarted) Dispatcher.BeginInvoke(f); }
    volatile bool videoActive;
    Task? retiring;
    internal bool VideoActive=>videoActive;
    void Begin()
    {
        Host.Visibility=Visibility.Visible;
        Landing.Visibility=Visibility.Collapsed;
        if(engine!=null)return;
        videoActive=true;
        FloatChrome(true);
        Host.UpdateLayout();
        customKeys.Clear();
        string bindings=Path.Combine(folder,"input.conf");
        if(File.Exists(bindings))
        {
            try { foreach(var line in File.ReadLines(bindings)) customKeys.Add(line.TrimStart().Split([' ','\t'],2)[0]); }
            catch(IOException ex) { Error(ex.Message); }
        }
        var library=EnsureHub();
        engine=new PlayerSession(surface.Handle,folder,check,s=>Post(()=>Update(s)),s=>Post(()=>Error(s)),()=>Post(()=>Navigate("back")),library.RecordViewing);
        engine.Inspecting=pane is "info" or "list" or "tracks";
        engine.Start();
        ApplyPlayback();
        if(titlePicture!=null||prefs.Pictures.ContainsKey(category)) ApplyPicture();
    }
    void Error(string s)
    {
        if(opening && s.Contains("playback error")) {pendingSubs.Clear(); Idle();}
        AppLog.Write(folder,s);
#if PLAYER_CHECK
        if(check) failures.Add(s);
#endif
        Note(s.Length>260?s[..260]+"…":s,7000);
    }
    void Note(string s,int ms=3200,string? actionLabel=null,Action? action=null)
    {
        Notice.FlowDirection=prefs.Arabic?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
        Message.Text=s;
        noticeActionHandler=action;
        bool hasAction=!string.IsNullOrEmpty(actionLabel)&&action!=null;
        NoticeAction.Content=hasAction?actionLabel:"";
        NoticeAction.Visibility=hasAction?Visibility.Visible:Visibility.Collapsed;
        bool hidden=Notice.Visibility!=Visibility.Visible;
        Notice.Visibility=Visibility.Visible;
        if(hidden)Reveal(Notice);
        noticeUntil=Environment.TickCount64+ms;
        Wake();
    }
    void Wake()
    {
        moved=Environment.TickCount64;
        RevealControls();
        TopBar.Visibility=mini?Visibility.Collapsed:Visibility.Visible;
        Transport.Visibility=Visibility.Visible;
        if(floating)SyncChrome();
        surface.HidePointer(false);
    }
    void Tick()
    {
        long now=Environment.TickCount64;
        if(!holdingHud&&now>=hudUntil)
        {
            if(SharedHud.Child!=null)HideHud();
            else if(hudPopup?.IsOpen==true)ExpireHud();
        }
        if(now>=noticeUntil)
        {
            Notice.Visibility=Visibility.Collapsed;
            NoticeAction.Visibility=Visibility.Collapsed;
            noticeActionHandler=null;
        }
        if(engine?.Worker?.IsCompleted==true && !ending)
        {
            engine=null;
            state=null;
            Idle();
        }
        if(floating)SyncChrome();
        if(state?.Path is not {Length:>0})return;
        var pos=Forms.Cursor.Position;
        var local=PointFromScreen(new Point(pos.X,pos.Y));
        bool inside=local.X>=0 && local.Y>=0 && local.X<ActualWidth && local.Y<ActualHeight;
        UpdateChrome(inside,inside && pos!=pointer,now);
        pointer=pos;
    }
    void UpdateChrome(bool inside,bool motion,long now)
    {
        if(motion)Wake();
        if(!inside)surface.HidePointer(false);
        if(HeaderMenuOpen || QuickVisible || pane!="" || dragging || volume.IsMouseCaptureWithin || state?.Paused!=false)return;
        if(inside && (now-moved<=2600 || TopBar.IsMouseOver || Transport.IsMouseOver))return;
        HideControls(inside);
        if(inside&&IsActive)surface.HidePointer(true);
    }
    void Idle()
    {
        ClearPreview();
        CancelSubtitleJob();
        syncCache=null;
        details=null;
        EndHoldSpeed();
        DrawChapterMarkers([],0);
        EpisodeActions.Visibility=Visibility.Collapsed;
        CloseCredits();
        opening=false;
        if(mini) Mini();
        if(full) Full();
        if(engine!=null){engine.Stop();retiring=engine.Worker;engine=null;}
        FlushPicture();currentPlan=null;titlePicture=null;state=null;
        DismissOverlays();
        if(pane=="sync" || pane.StartsWith("share-"))HideSide();
        videoActive=false;
        FloatChrome(false);
        Host.Visibility=Visibility.Collapsed;
        Landing.Visibility=Visibility.Visible;
        SetPlayingTitle(null);
        Wake();
        Last();
    }
    void Update(Playback s)
    {
        if(ending)return;
        var old=state;
        state=s;
        subtitleSize.Observe(s.SubScale,old?.Path!=s.Path || old?.Index!=s.Index);
        if(old?.Path!=s.Path || old?.Index!=s.Index){
            DismissOverlays();
            ClearPreview();ResetEpisodeChoice();CancelSubtitleJob();syncCache=null;
            if(pane=="tracks")details=null;
        }
        if(pane=="sync"){
            if(old?.Path!=s.Path||old?.Sub!=s.Sub)Switch("tracks");
            else updateLine?.Invoke();
        }
        if(s.Path!="" && old?.Path!=s.Path && currentPlan is {} plan)
        {
            bool member=plan.Files.ContainsKey(s.Path);
            if(member!=(titlePicture!=null))
            {
                FlushPicture();
                titlePicture=member?plan.ResolvePicture(prefs.For(category)):null;
                ApplyPicture();
            }
        }
        if(s.Details!=null)
        {
            var previous=details;
            details=s.Details;
            CheckDrops(s,previous);
            if(engine!=null)engine.WatchDrops=ActivePicture.Preset is "Anime4K High" or "Anime4K Ultra";
            if(pane=="info" && info!=null) info.Text=details.Info;
            else if(pane=="list" && (previous==null || !previous.Paths.SequenceEqual(details.Paths) || old?.Index!=s.Index)) DrawPane();
            else if(pane=="tracks" && (previous==null || !previous.Audio.SequenceEqual(details.Audio) ||
                !previous.Subs.SequenceEqual(details.Subs) || !previous.Chapters.SequenceEqual(details.Chapters) ||
                old?.Audio!=s.Audio || old?.Sub!=s.Sub || old?.Secondary!=s.Secondary || old?.Chapter!=s.Chapter)) DrawPane();
            DrawChapterMarkers();
        }
        else if(Math.Abs(s.Duration-(old?.Duration??-1))>0.5)DrawChapterMarkers();
        if(s.Path!="")
        {
            opening=false;
            foreach(var sub in pendingSubs) AddSub(sub);
            pendingSubs.Clear();
            if (Host.Visibility!=Visibility.Visible) { Host.Visibility=Visibility.Visible; Landing.Visibility=Visibility.Collapsed; }
            if(old?.Path!=s.Path)SetPlayingTitle(s.Path);
        }
        else if(!opening && old?.Path is {Length:>0}) Idle();
        TrackFeedback(old,s);
        ShowEpisodeActions(s);
        syncing=true;
        try
        {
            if(!dragging)
            {
                Seek.Maximum=Math.Max(.1,s.Duration);
                Seek.Value=s.Time;
                Elapsed.Text=Clock(s.Time);
            }
            if(old==null || (long)old.Duration!=(long)s.Duration)Total.Text=Clock(s.Duration);
            play.Kind=s.Paused||s.Path==""?"play":"pause";
            speaker.Kind=s.Muted||s.Volume==0?"speaker-slash":"speaker-high";
            if(!volume.IsMouseCaptureWithin)volume.Value=s.Volume;
            if(old?.Speed!=s.Speed)speed.Content=$"{s.Speed:0.##}×";
            if(s.Path!="") {prefs.Volume=s.Volume; prefs.Mute=s.Muted;}
            if(s.Paused && old?.Paused!=true) Wake();
            else if(s.Paused||showingPause)SyncChrome();
        }
        finally {syncing=false;}
    }
    int dropSamples;
    string? warningPath;
    void CheckDrops(Playback sample,Details? previous)
    {
        if(sample.Path!=state?.Path)return;
        if(sample.Path!=warningPath){warningPath=sample.Path;dropSamples=0;}
        if(sample.Paused||sample.Time<2||previous==null||details==null)return;
        string mode=ActivePicture.Preset;
        if(mode is not ("Anime4K High" or "Anime4K Ultra"))return;
        if(details.Dropped>=previous.Dropped+3&&details.Dropped>=8&&++dropSamples==3)
            Note(L("تكرار سقوط الإطارات. جرّب Anime4K Balanced أو Performance.","Repeated dropped frames. Try Anime4K Balanced or Performance."),5200);
    }
    void Toggle()
    {
        if (state?.Path is {Length:>0}) engine?.Cmd("cycle","pause");
        else if(details?.Paths is {Length:>0} paths) Play(new(paths,category));
        else Choose();
    }
    internal bool TryVolumeArrow(string key)
    {
        if(key is not ("UP" or "DOWN") || customKeys.Contains(key))return false;
        AdjustVolume(key=="UP"?4:-4);
        return true;
    }
    void AdjustVolume(int by)
    {
        volume.Value=Math.Clamp(volume.Value+by,0,100);
        Wake();
    }
    void VolumeHud()
    {
        bool quiet=state?.Muted==true||volume.Value==0;
        Feedback((state?.Muted==true?L("مكتوم  ","Muted  "):"")+$"{Math.Round(volume.Value)}%",
            quiet?"speaker-slash":"speaker-high",quiet?0:volume.Value/100);
    }
    void Last()
    {
        recent=new ProgressStore(folder).Read().FirstOrDefault(m=>(hub?.ShowRecent(m.Path)??true)&&File.Exists(m.Path)&&File.GetLastWriteTimeUtc(m.Path).Ticks==m.Stamp);
        Continue.Visibility=recent==null?Visibility.Collapsed:Visibility.Visible;
        if(recent!=null) Continue.Content=new TextBlock{Text=L("متابعة","Resume")+"    "+Clock(recent.Position)+"    "+Path.GetFileName(recent.Path),TextTrimming=TextTrimming.CharacterEllipsis};
    }
    void Resume(object sender,RoutedEventArgs e){if(recent!=null)Play(new([recent.Path]));}
    static string[] Pick(string filter="All files|*.*",bool many=true)
    {
        var dialog=new Microsoft.Win32.OpenFileDialog{Filter=filter,Multiselect=many,CheckFileExists=true};
        return dialog.ShowDialog()==true?dialog.FileNames:[];
    }
    void Choose(bool append=false)
    {
        var files=Pick("Video & audio|"+string.Join(';',LocalFiles.Video.Select(ext=>"*"+ext))+"|All files|*.*");
        if(files.Length>0) Files(files,append);
    }
    void ChooseFolder()
    {
        var d=new Microsoft.Win32.OpenFolderDialog();
        if(d.ShowDialog()==true) Files([d.FolderName]);
    }
    [System.Runtime.InteropServices.DllImport("shlwapi.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern int StrCmpLogicalW(string a,string b);
    void Files(string[] files,bool append=false)
    {
        try
        {
            var paths=files.SelectMany(f=>Directory.Exists(f)
                ? Directory.EnumerateFiles(f).Where(p=>LocalFiles.Video.Contains(Path.GetExtension(p),StringComparer.OrdinalIgnoreCase))
                    .Order(Comparer<string>.Create(StrCmpLogicalW)).AsEnumerable() : [f]).Where(File.Exists).Select(Path.GetFullPath).ToArray();
            bool Subtitle(string p)=>LocalFiles.Sub.Contains(Path.GetExtension(p),StringComparer.OrdinalIgnoreCase);
            string[] videos=paths.Where(p=>!Subtitle(p)).ToArray();
            if(videos.Length>0) Play(new(videos, state?.Path is {Length:>0} && !append ? "general" : category, append));
            else if(paths.Length==0 || state?.Path is not {Length:>0}) {Note(L("اختر ملف فيديو أولًا","Open a video first"));return;}
            foreach(var sub in paths.Where(Subtitle))
            {
                if(videos.Length==0) AddSub(sub);
                else pendingSubs.Add(sub);
            }
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or ArgumentException){Error(e.Message);}
    }
    readonly List<string> pendingSubs=[];
    void DropFiles(object sender,DragEventArgs e)
    {
        if(e.Data.GetData(DataFormats.FileDrop) is string[] files) Files(files);
    }
    public void Play(PlayRequest request)
    {
        var plan=request.Append?null:hub?.Direct(request.Files);
        StartQueue(request,plan);
    }
    int playVersion;
    async void StartQueue(PlayRequest request,Library.QueuePlan? queue)
    {
        if(request.Files.Length==0 || ending || returning || changingTray)return;
        int version=++playVersion;
        if(retiring!=null)
        {
            await retiring;
            if(version!=playVersion||ending||returning)return;
            retiring=null;
        }
        if(hub?.IsVisible==true)Remember();
        hub?.Hide();
        if(!request.Append)
        {
            FlushPicture();
            bool refresh=category!=request.Category || titlePicture!=null || queue!=null;
            category=request.Category;currentPlan=queue;
            titlePicture=queue?.ResolvePicture(prefs.For(category));
            if(engine!=null && refresh)ApplyPicture();
        }
        opening=!request.Append||state?.Path is not {Length:>0};
        Wake();
        Begin();
        if(queue!=null)
        {
            queue.AudioPriority=queue.Work.Audio!=""?queue.Work.Audio:prefs.AudioLanguage;
            queue.SubtitlePriority=prefs.SubtitleLanguage(queue.Work.Sub=="ara,ar,eng,en"?null:queue.Work.Sub);
        }
        engine!.Open(request.Files,request.Append,queue);

    }
    void DragTitle(object sender,MouseButtonEventArgs e)
    {
        if(e.ChangedButton!=MouseButton.Left)return;
        if(e.ClickCount==2) Maximize();
        else if(!full) DragMove();
    }
    void Maximize() { if(full) Full(); else WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized; }
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
    [DllImport("dwmapi.dll")]
    static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out int value,int size);
    void Full()
    {
        // Suppress Windows' intermediate restore animation only during this toggle.
        const int transitionsForcedDisabled=3;
        var hwnd=new System.Windows.Interop.WindowInteropHelper(this).Handle;
        int disable=1;
        bool reset=DwmGetWindowAttribute(hwnd,transitionsForcedDisabled,out int previous,sizeof(int))==0
            && previous==0 && DwmSetWindowAttribute(hwnd,transitionsForcedDisabled,ref disable,sizeof(int))==0;
        try { ChangeFullscreen(hwnd); }
        finally
        {
            if(reset)DwmSetWindowAttribute(hwnd,transitionsForcedDisabled,ref previous,sizeof(int));
        }
    }
    void ChangeFullscreen(IntPtr hwnd)
    {
        if(mini)Mini();
        if(!full)
        {
            prior=WindowState; priorTop=Topmost;
            restore=RestoreBounds;
            var display=Forms.Screen.FromHandle(hwnd).Bounds;
            var dpi=VisualTreeHelper.GetDpi(this);
            ResizeMode=ResizeMode.NoResize;
            Left=display.X/dpi.DpiScaleX; Top=display.Y/dpi.DpiScaleY;
            Width=display.Width/dpi.DpiScaleX; Height=display.Height/dpi.DpiScaleY;
            if(prior==WindowState.Maximized) WindowState=WindowState.Normal;
            Topmost=true;full=true;
            if(VideoActive)FloatChrome(true);
        }
        else RestoreSize();
        Wake();
    }
    void RestoreSize()
    {
        mini=full=false;
        FloatChrome(VideoActive&&!ending);
        MinWidth=750;MinHeight=465;ResizeMode=ResizeMode.CanResize;
        if(prior==WindowState.Maximized)WindowState=prior;
        Left=restore.Left;Top=restore.Top;Width=restore.Width;Height=restore.Height;
        Topmost=priorTop;WindowState=prior;
    }
    void Mini()
    {
        HideHud();
        if(full)Full();
        if(!mini)
        {
            if(state?.Path is not {Length:>0})return;
            HideSide();
            CloseCredits();
            FloatChrome(false);
            prior=WindowState;priorTop=Topmost;
            WindowState=WindowState.Normal;
            restore=new(Left,Top,Width,Height);
            MinWidth=390;MinHeight=220;Width=496;Height=279;
            Topmost=true;mini=true;
        }
        else RestoreSize();
        SetMiniControls();
        Wake();
    }
    void Keys(object sender,KeyEventArgs e)
    {
        if(pane=="sync" && e.OriginalSource is ListBox or ListBoxItem && e.Key is Key.Enter or Key.Up or Key.Down or Key.Home or Key.End or Key.PageDown or Key.PageUp)return;
        if(Keyboard.FocusedElement is TextBox or PasswordBox or ComboBox && e.Key!=Key.System && e.Key!=Key.Escape &&
           !(hub?.IsVisible==true && Keyboard.Modifiers==ModifierKeys.Control && e.Key==Key.F))return;
        var key=e.Key==Key.System?e.SystemKey:e.Key;
        var mods=Keyboard.Modifiers;
        if(mods.HasFlag(ModifierKeys.Alt)&&key==Key.F4)return;
        if(key is Key.BrowserBack or Key.BrowserForward ||
           mods==ModifierKeys.Alt && key is Key.Left or Key.Right && !customKeys.Contains(key==Key.Left?"Alt+LEFT":"Alt+RIGHT"))
        {e.Handled=true;Browse(key is Key.Right or Key.BrowserForward);return;}
        if(Seek.IsKeyboardFocusWithin && mods==ModifierKeys.None && key is Key.Left or Key.Right or Key.Home or Key.End)return;
        e.Handled=true; Wake();
        if(hub?.IsVisible==true)
        {
            if(mods==ModifierKeys.Control && key==Key.F && hub.FocusSearch())return;
            if(key==Key.Escape){if(!hub.EscapeSearch())hub.Back();}
            else e.Handled=false;
            return;
        }
        if(key==Key.Escape&&QuickVisible){CloseQuick();Shell.Focus();return;}
        if(key==Key.Escape){if(full)Full();else if(pane!="")HideSide();else if(mini)Mini();else Navigate("back");return;}
        if(mods==ModifierKeys.Control && key==Key.J && engine!=null && state?.Path is {Length:>0} &&
            !customKeys.Any(k=>k.Equals("Ctrl+j",StringComparison.OrdinalIgnoreCase)))
        {
            var next=ActivePicture.NextAnimeQuality();
            SelectQuality(next);
            if(pane is "image" or "basic-video" or "basic")DrawPane();
            return;
        }
        if(mods==ModifierKeys.Control && key==Key.O){Choose();return;}
        if(engine!=null && mods==ModifierKeys.Control)
        {
            if(key is Key.OemPlus or Key.Add && !customKeys.Contains("Ctrl++") && !customKeys.Contains("Ctrl+="))
            {
                ApplySubtitleScale(CurrentSubtitleSize()+.1,showFeedback:true);
                if(pane is "tracks" or "basic-audio" or "subtitles")DrawPane();
                return;
            }
            if(key is Key.OemMinus or Key.Subtract && !customKeys.Contains("Ctrl+-"))
            {
                ApplySubtitleScale(CurrentSubtitleSize()-.1,showFeedback:true);
                if(pane is "tracks" or "basic-audio" or "subtitles")DrawPane();
                return;
            }
            if(key is Key.D0 or Key.NumPad0 && !customKeys.Contains("Ctrl+0"))
            {
                ApplySubtitleScale(1,showFeedback:true);
                if(pane is "tracks" or "basic-audio" or "subtitles")DrawPane();
                return;
            }
        }
        if(engine!=null && mods==ModifierKeys.None && key is Key.Space or Key.F or Key.Q)
        {
            // Honor an explicit input.conf binding before applying the host shortcut.
            string name=key==Key.Space?"SPACE":key.ToString().ToLowerInvariant();
            if(customKeys.Contains(name)){engine.Cmd("keypress",name);return;}
        }
        if(mods==ModifierKeys.None && key==Key.F){Full();return;}
        if(mods==ModifierKeys.None && key==Key.Space){HandleSpaceDown(e.IsRepeat);return;}
        if(mods==ModifierKeys.None && key==Key.Q){Navigate("back");return;}
        if(engine!=null && mods==ModifierKeys.None && key==Key.S && state?.Path is {Length:>0} && !customKeys.Contains("s")){TakeScreenshot();return;}
        if(engine==null){e.Handled=false;return;}
        string k=key switch{
            Key.Left=>"LEFT",Key.Right=>"RIGHT",Key.Up=>"UP",Key.Down=>"DOWN",Key.Home=>"HOME",Key.End=>"END",
            Key.Enter=>"ENTER",Key.Tab=>"TAB",Key.Back=>"BS",Key.Delete=>"DEL",Key.PageUp=>"PGUP",Key.PageDown=>"PGDWN",
            Key.OemComma=>",",Key.OemPeriod=>".",Key.OemOpenBrackets=>"[",Key.OemCloseBrackets=>"]",Key.OemMinus=>"-",
            Key.OemPlus=>"=",Key.OemQuestion=>"/",Key.OemSemicolon=>";",Key.OemQuotes=>"'",Key.OemPipe=>"\\",
            >=Key.A and <=Key.Z=>key.ToString().ToLowerInvariant(),>=Key.D0 and <=Key.D9=>key.ToString()[1..],
            >=Key.F1 and <=Key.F24=>key.ToString(),_=>""};
        if(k==""){e.Handled=false;return;}
        if(mods.HasFlag(ModifierKeys.Shift)) k=key>=Key.A && key<=Key.Z?k.ToUpperInvariant():"Shift+"+k;
        if(mods.HasFlag(ModifierKeys.Control)) k="Ctrl+"+k;
        if(mods.HasFlag(ModifierKeys.Alt)) k="Alt+"+k;
        if(TryVolumeArrow(k))return;
        if(k is "LEFT" or "RIGHT" && !customKeys.Contains(k))
        {
            JumpBy(k=="LEFT"?-5:5);
            return;
        }
        engine.Cmd("keypress",k);
    }
    void KeyReleased(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.Space&&holdSpaceArmed)
        {
            e.Handled=true;
            HandleSpaceUp();
        }
    }
    async void OnClosing(object? sender,CancelEventArgs e)
    {
        if(closed)return;
        e.Cancel=true;
        if(ending||dismissing||changingTray)return;
        if(!check && !exitWorkspace && prefs.CloseToTray && !SystemShutdown)
        {
            MoveToTray(animate:true);return;
        }
        DismissOverlays();EndHoldSpeed();FlushPicture();ending=true;FloatChrome(false);ReleaseWorkspaceTray();
        timer.Stop();activationWatch?.Unregister(null);activation?.Dispose();homeWatch?.Unregister(null);homeSignal?.Dispose();
        try
        {
            var dismissal=DismissWorkspace();
            engine?.Stop();
            await dismissal;
            if(engine?.Worker is Task t) await t;
            if(retiring is Task r)await r;
            if(!check) LocalFiles.Write(Preferences,prefs);
        }
        catch(Exception ex){AppLog.Write(folder,ex.Message);}
        hub?.Shutdown();
        closed=true;
        foreach(var file in extracted) try {File.Delete(file);} catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {AppLog.Write(folder,ex.Message);}
        _ = Dispatcher.BeginInvoke(Close);
    }
}
