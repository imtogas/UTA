using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using UTA.App;
using UTA.Ui;

namespace UTA.Library;
internal sealed partial class Hub
{
    bool reading;
    bool collapsed{get=>Owner.SidebarCollapsed;set=>Owner.SidebarCollapsed=value;}
    (bool,bool)? lastRail;
    readonly List<Action> railHighlights=[];
    void RefreshRail()
    {
        language.Content=arabic()?"English":"العربية";
        var key=(collapsed,arabic());
        if(lastRail!=key)
        {
            lastRail=key;
            railHighlights.Clear();
            rail.Children.Clear();
            Sidebar();
        }
        foreach(var highlight in railHighlights)highlight();
    }
    int? selected;
    double previous,location;
    readonly DispatcherTimer pulse=new(){Interval=TimeSpan.FromSeconds(3)};
    TextBlock? captureState,lastClip;
    string? clip;
    void RestoreScroll(double value)
    {
        var scene=lastScene;
        Dispatcher.BeginInvoke(()=>{if(scene==lastScene)scroll.ScrollToVerticalOffset(value);},DispatcherPriority.Loaded);
    }
    internal void Back()
    {
        if(detail!=""){detail="";selected=null;limit=listLimit;Render();RestoreScroll(previous);}
        else if(page!="home")Go(page=="library"||page=="sources"?"home":"library");
        else Owner.Section("player");
    }
    internal void Episodes(string? path)
    {
        if(path!=null && assets.FirstOrDefault(x=>x.Path==path) is {} f)
        {
            if(detail!=f.Show){detail=f.Show;location=0;selected=null;}
            if(selected!=null&&f.Name.Part!="Extra")selected=f.Name.Season;
        }
        Open(detail==""?"library":null);
    }
    Button language=null!;
    DockPanel Chrome()
    {
        var bar=new DockPanel{Height=48,Background=B("#131A23"),FlowDirection=FlowDirection.LeftToRight};
        var controls=new StackPanel{Orientation=Orientation.Horizontal,Margin=new(4)};
        DockPanel.SetDock(controls,Dock.Right);bar.Children.Add(controls);
        foreach(var (kind,action) in new (string,Action)[]{("minus",()=>Owner.WindowState=WindowState.Minimized),("square",Resize),("x",Owner.Close)})
        {
            var b=Btn(new PhIcon{Kind=kind,Size=16},action);b.Background=Brushes.Transparent;b.Padding=new(10,3,10,3);controls.Children.Add(b);
        }
        language=Btn(arabic()?"English":"العربية",()=>{Owner.Section("lang");Open();});
        language.Background=Brushes.Transparent;language.Padding=new(12,3,12,3);
        DockPanel.SetDock(language,Dock.Right);bar.Children.Add(language);
        var brand=new StackPanel{Orientation=Orientation.Horizontal,Margin=new(19,0,0,0),Background=Brushes.Transparent};
        brand.Children.Add(new Image{Source=new BitmapImage(new Uri("pack://application:,,,/UTA;component/Assets/Branding/UTA-Mark.png")),Height=28});
        brand.Children.Add(T("U T A",16,"#FFFFFF",true));if(!AppInfo.IsRelease)brand.Children.Add(T("DEV",11,mint,true));
        brand.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2)Resize();else Owner.DragMove();};
        bar.Children.Add(brand);return bar;
        void Resize()=>Owner.WindowState=Owner.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
    }
    void Sidebar()
    {
        rail.Width=collapsed?54:186;rail.Margin=new(8,5,8,8);
        void Group(string label)
        {
            if(!collapsed){var t=T(label,11,muted,true);t.Margin=new(15,13,0,4);rail.Children.Add(t);}
            else rail.Children.Add(new Border{Height=1,Margin=new(8,6,8,6),Background=B(panel)});
        }
        void Nav(string icon,string name,Action run,Func<bool>? selectedPage=null)
        {
            var line=new StackPanel{Orientation=Orientation.Horizontal};
            var glyph=new PhIcon{Kind=icon,Size=19,VerticalAlignment=VerticalAlignment.Center};
            line.Children.Add(glyph);
            var txt=T(name,14);
            if(!collapsed){txt.Margin=new(13,0,0,0);line.Children.Add(txt);}
            var b=Btn(line,run);b.Height=36;b.HorizontalAlignment=HorizontalAlignment.Stretch;b.Margin=new(1);b.Padding=new(13,2,8,2);
            b.ToolTip=name;
            void Paint()
            {
                bool active=selectedPage?.Invoke()==true;
                txt.Foreground=glyph.Foreground=B(active?mint:"#D7E2EC");
                txt.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
                b.Background=active?B("#15372F"):b.IsMouseOver?B("#232A32"):Brushes.Transparent;
            }
            railHighlights.Add(Paint);
            b.MouseEnter+=(_,_)=>Paint();
            b.MouseLeave+=(_,_)=>Paint();
            rail.Children.Add(b);
        }
        Nav("rows",L("القائمة","Menu"),()=>{collapsed=!collapsed;RefreshRail();});
        Group(L("مساحة العمل","WORKSPACE"));
        Nav("app-window",Label("home"),()=>Go("home"),()=>page=="home"&&detail=="");
        Group(L("التصوير والمونتاج","CAPTURE & STUDIO"));
        Nav("video-camera",L("التصوير","Capture"),()=>Access("capture"));
        Nav("scissors",L("المونتاج","Studio"),()=>Access("studio"));
        Nav("image",L("المعرض","Gallery"),()=>Access("clips"));
        Group(L("الوسائط","MEDIA"));
        Nav("monitor-play",L("المشغّل","Player"),()=>Owner.Section("player"));
        foreach(var (key,icon) in new[]{("library","stack"),("anime","sparkle"),("movies","film-strip"),("series","video"),("favorites","star"),("history","clock-counter-clockwise")})
            Nav(icon,Label(key),()=>Go(key),()=>page==key||key=="library"&&page is "new" or "all" or "extras" or "local" or "continue" or "unmatched" or "unwatched");
        Group(L("عام","GENERAL"));
        Nav("gear-six",L("الإعدادات","Settings"),()=>Go("sources"),()=>page=="sources");
        Nav("user-circle",L("عن UTA","About"),()=>Owner.Section("about"));
        Nav("sign-out",L("إنهاء ","Exit ")+AppInfo.Name,()=>Owner.Section("exit"));
    }
    void Home()
    {
        var banner=new DockPanel{Margin=new(4,6,4,16),FlowDirection=FlowDirection.LeftToRight};
        banner.Children.Add(new Image{Source=new BitmapImage(new Uri("pack://application:,,,/UTA;component/Assets/Branding/UTA-Mark.png")),Height=50,Margin=new(6,0,10,0)});
        var heading=new StackPanel();
        heading.Children.Add(T("UTA",23,"#F2F3F5",true));
        heading.Children.Add(T("Every moment has a rhythm.",15,muted));
        banner.Children.Add(heading);body.Children.Add(banner);
        var capture=new StackPanel{Margin=new(6)};
        var line=new DockPanel();
        var controls=new WrapPanel();
        controls.Children.Add(IconAction("film-strip",L("حفظ لقطة","Save clip"),()=>Command("save"),true));
        controls.Children.Add(IconAction("video-camera",L("تسجيل","Record"),()=>Command("record")));
        DockPanel.SetDock(controls,Dock.Right);line.Children.Add(controls);
        line.Children.Add(T(L("التصوير والمونتاج","Capture & Studio"),19,"#F2F3F5",true));capture.Children.Add(line);
        captureState=T("…",15,mint);capture.Children.Add(captureState);
        lastClip=T("",13,muted);lastClip.Cursor=Cursors.Hand;lastClip.MouseLeftButtonUp+=(_,_)=>{if(clip!=null && File.Exists(clip))Owner.Play(new([clip]));};
        capture.Children.Add(lastClip);body.Children.Add(Tile(capture));ReadCapture();pulse.Start();
        Row(IconAction("folder-open",L("فتح ملف","Open file"),()=>Owner.Section("file")),
            IconAction("stack",L("إضافة مجلد وسائط","Add media folder"),()=>FolderMenu()),
            IconAction("scissors",L("فتح المونتاج","Open Studio"),()=>Access("studio"))).Margin=new(0,2,0,10);
        Shelf("continue",shows.Values.Where(InContinue).OrderByDescending(LastContinue));
        Shelf("new",shows.Values.OrderByDescending(a=>a.Max(x=>x.Added)));
        if(shows.Count==0)Say(L("أضف مجلد وسائط لعرض أحدث الأعمال ومتابعة المشاهدة هنا.","Add a media folder to see recent titles and continue watching here."));
    }
    static bool Running(string name)
    {
        if(!Mutex.TryOpenExisting(name,out var m))return false;m.Dispose();return true;
    }
    async void ReadCapture()
    {
        if(reading||captureState==null)return;
        reading=true;
        try{
            var json=Running(AppInfo.EngineMutex)?await PipeClient.SendAsync("status",500):null;
            var s=json==null?null:JsonSerializer.Deserialize<StatusDto>(json,Ipc.Json);
            string On(bool value)=>value?L("يعمل","On"):L("متوقف","Off");
            captureState.Text=s==null?L("التصوير متوقف   ·   الإعادة والحفظ الذكي متوقفان","Capture, Instant Replay and Smart Save are off"):
                L("المحرك يعمل    ·    التسجيل ","Engine on    ·    Recording ")+On(s.Engine?.Recording==true)+"    ·    Instant Replay   "+(s.Engine?.BufferActive==true?TimeSpan.FromSeconds(s.Engine.BufferSeconds).ToString(@"mm\:ss"):On(false))+"    ·    Smart Save   "+(s.Voice?.Mode??"—");
            clip=s?.LastClip;
            if(lastClip!=null)lastClip.Text=L("آخر لقطة    ","Last clip    ")+(clip==null?"—":Path.GetFileName(clip));
        }catch(Exception){captureState.Text=L("تعذّر قراءة حالة الالتقاط","Capture status unavailable");}
        finally{reading=false;}
    }
    async void Command(string name)
    {
        try{
            if(!Running(AppInfo.EngineMutex))
            {
                settingsGroup=7;
                Go("sources");
                return;
            }
            if(name=="record"&&!Confirm(L("بدء التسجيل أو إيقاف التسجيل الحالي؟","Start or stop recording?")))return;
            await PipeClient.SendAsync(name);ReadCapture();
        }catch(Exception e){status.Text=e.Message;}
    }
    async void Access(string key)
    {
        try{
            if(key=="capture"&&!Running(AppInfo.EngineMutex))status.Text=L("إعدادات الالتقاط. المحرك متوقف.","Capture settings. Engine off.");
            using var settings=Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--settings"){UseShellExecute=false});
            for(int i=0;i<60 && !ending;i++)
            {
                if(EventWaitHandle.TryOpenExisting(AppInfo.SettingsShowEvent+"."+key,out var signal))
                {using(signal)signal.Set();return;}
                await Task.Delay(160,lifetime.Token);
            }
        }catch(Exception e){if(!ending)status.Text=e.Message;}
    }
    void Shelf(string tab,IEnumerable<Asset[]> list)
    {
        var items=list.Take(8).ToList();if(items.Count==0)return;
        var all=Btn(L("عرض الكل","See all"),()=>Go(tab));all.Background=Brushes.Transparent;all.Foreground=B(mint);
        var heading=new DockPanel{Margin=new(2,8,2,0)};
        DockPanel.SetDock(all,Dock.Right);heading.Children.Add(all);
        heading.Children.Add(T(Label(tab),20,"#FFFFFF",true));body.Children.Add(heading);
        Cards(items,true,tab=="continue");
    }
    readonly SemaphoreSlim frames=new(1,1);
    readonly Dictionary<(string,long),BitmapSource> previews=[];
    void LocalArt(Border tile,Asset item)
    {
        var fallback=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        fallback.Children.Add(new PhIcon{Kind="film-strip",Size=25,Foreground=B("#4D807C"),HorizontalAlignment=HorizontalAlignment.Center});
        if(tile.Width>80||double.IsNaN(tile.Width))fallback.Children.Add(T(L("صورة غير متاحة","Artwork unavailable"),11,muted));
        tile.Background=B("#23262C");tile.Child=fallback;
        if(Owner.Testing)return;
        if(tile.IsLoaded)Load();else tile.Loaded+=(_,_)=>Load();
        async void Load()
        {
            var key=(item.Path,item.Stamp);
            try{
                if(!previews.TryGetValue(key,out var image))
                {
                    await Task.Delay(350,lifetime.Token);
                    await frames.WaitAsync(lifetime.Token);
                    try{
                        if(!tile.IsVisible||Owner.LibrarySuspended||GameMode.Busy)return;
                        if(!previews.TryGetValue(key,out image)){
                            image=await Task.Run(()=>{
                                Engine.Share.ClipTranscoder.Load(AppContext.BaseDirectory);
                                using var grab=new Engine.Share.FrameGrabber(item.Path);
                                var sample=Math.Clamp(item.Seconds*.18,1,55);
                                var bmp=grab.Grab(sample,320,exact:false)?.ToBitmap();bmp?.Freeze();return bmp;
                            },lifetime.Token);
                            if(image==null||Blank(image))return;
                            if(previews.Count>=48)previews.Remove(previews.Keys.First());
                            previews[key]=image;
                            await Task.Delay(220,lifetime.Token);
                        }
                    }finally{frames.Release();}
                }
                if(!tile.IsVisible)return;
                tile.Background=new ImageBrush(image){Stretch=Stretch.UniformToFill,RelativeTransform=arabic()?new ScaleTransform(-1,1,.5,.5):Transform.Identity};
                tile.Child=new Border{Background=B("#CE050B19"),VerticalAlignment=VerticalAlignment.Bottom,Child=T(L("صورة محلية","Local thumbnail"),11)};
            }catch(Exception ex){if(!ending)Player.AppLog.Write(db.Folder,ex.Message);}
        }
    }
    static bool Blank(BitmapSource image)
    {
        if(image.PixelWidth<4 || image.PixelHeight<4)return true;
        var converted=new FormatConvertedBitmap(image,PixelFormats.Gray8,null,0);
        var pixel=new byte[1];
        int min=255,max=0;
        for(int y=1;y<=3;y++)
            for(int x=1;x<=3;x++)
            {
                converted.CopyPixels(new Int32Rect(image.PixelWidth*x/4,image.PixelHeight*y/4,1,1),pixel,1,0);
                min=Math.Min(min,pixel[0]);max=Math.Max(max,pixel[0]);
            }
        return max<18 || min>241;
    }
}
