using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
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
        navigationGlass.Background=Glass.Surface;
        language.Content=arabic()?"English":"العربية";
        var key=(collapsed,arabic());
        if(lastRail!=key)
        {
            lastRail=key;
            railMarker=null;railGlass.Visibility=Visibility.Hidden;railHighlights.Clear();
            rail.Children.Clear();
            Sidebar();
        }
        foreach(var highlight in railHighlights)highlight();
        if(railMarker==null)railGlass.Visibility=Visibility.Hidden;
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
        var bar=new DockPanel{Height=52,Background=Glass.Card,FlowDirection=FlowDirection.LeftToRight};
        var controls=Owner.WindowCommands(false);
        DockPanel.SetDock(controls,Dock.Right);bar.Children.Add(controls);
        language=Btn(arabic()?"English":"العربية",()=>{Owner.Section("lang");Open();});
        language.Background=Glass.Inset;language.Padding=new(12,3,12,3);language.Height=32;
        DockPanel.SetDock(language,Dock.Right);bar.Children.Add(language);
        var brand=new StackPanel{Orientation=Orientation.Horizontal,Margin=new(19,0,0,0),Background=Brushes.Transparent};
        var mark=new Image{Height=28};
        mark.SetResourceReference(Image.SourceProperty,"UtaLogo");
        brand.Children.Add(mark);
        brand.Children.Add(T("UTA",19,"#FFFFFF",true));
        if(!AppInfo.IsRelease)brand.Children.Add(new Border{CornerRadius=new(7),Background=Glass.Selected,
            Child=T("DEV",11,mint,true),VerticalAlignment=VerticalAlignment.Center});
        brand.MouseLeftButtonDown+=(_,e)=>{if(e.ClickCount==2)Resize();else Owner.DragMove();};
        bar.Children.Add(brand);return bar;
        void Resize()=>Owner.WindowState=Owner.WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
    }
    // One moving background below the buttons, in the same scrolling coordinate space.
    readonly Border railGlass=new(){
        CornerRadius=new(12),BorderThickness=new(1),BorderBrush=Glass.Edge,IsHitTestVisible=false,
        Background=Glass.Navigation,
        Height=38,VerticalAlignment=VerticalAlignment.Top,Margin=new(7,0,7,0),Visibility=Visibility.Hidden,
        RenderTransform=new TranslateTransform(),
        Child=new Border{Width=3,Height=17,Margin=new(5,0,5,0),CornerRadius=new(2),
            Background=B("#FF7897"),HorizontalAlignment=HorizontalAlignment.Left}
    };
    FrameworkElement? railMarker;
    void PositionSelection(bool animate)
    {
        if(railMarker is not {IsLoaded:true,ActualHeight:>0} target)return;
        var slide=(TranslateTransform)railGlass.RenderTransform;
        double y=target.TranslatePoint(new Point(),(UIElement)rail.Parent).Y+1;
        double from=slide.Y;
        bool move=animate&&railGlass.IsVisible&&Owner.DialogMotion&&Math.Abs(y-from)>1;
        slide.Y=y;
        slide.BeginAnimation(TranslateTransform.YProperty,move?
            new DoubleAnimation(from,y,TimeSpan.FromMilliseconds(185)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop}:null);
        railGlass.Visibility=Visibility.Visible;
    }
    void Sidebar()
    {
        rail.Width=collapsed?54:194;rail.Margin=new(6,5,6,8);
        void Group(string label)
        {
            if(!collapsed){var t=T(label,11,muted,true);t.Margin=new(15,13,0,4);rail.Children.Add(t);}
            else rail.Children.Add(new Border{Height=1,Margin=new(8,6,8,6),Background=B(panel)});
        }
        void Nav(string icon,string name,Action run,Func<bool>? selectedPage=null)
        {
            var line=new StackPanel{Orientation=Orientation.Horizontal};
            var glyph=new PhIcon{Kind=icon,Size=20,VerticalAlignment=VerticalAlignment.Center};
            line.Children.Add(glyph);
            var txt=T(name,15);
            if(!collapsed){txt.Margin=new(13,0,0,0);line.Children.Add(txt);}
            var b=Btn(line,run);b.Height=38;b.HorizontalAlignment=HorizontalAlignment.Stretch;b.Margin=new(1);
            b.Padding=collapsed?new(0):new(16,2,8,2);
            if(collapsed)b.HorizontalContentAlignment=HorizontalAlignment.Center;
            b.ToolTip=name;
            var slot=new Grid();
            slot.Children.Add(b);
            b.BorderThickness=new(0);
            b.BorderBrush=Brushes.Transparent;
            System.Windows.Automation.AutomationProperties.SetName(b,name);
            slot.Loaded+=(_,_)=>{if(railMarker==slot)PositionSelection(false);};
            void Paint()
            {
                bool active=selectedPage?.Invoke()==true;
                if(active&&railMarker!=slot)
                {
                    railMarker=slot;
                    PositionSelection(true);
                }
                else if(!active&&railMarker==slot)railMarker=null;
                txt.Foreground=B(active?"#FFFFFF":"#DBDDE2");
                glyph.Foreground=B(active?"#FF99B0":"#C8C4CE");
                glyph.Weight=active?PhWeight.Duotone:PhWeight.Regular;
                txt.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
                b.Background=!active&&b.IsMouseOver?Glass.Inset:Brushes.Transparent;
            }
            railHighlights.Add(Paint);
            b.MouseEnter+=(_,_)=>Paint();
            b.MouseLeave+=(_,_)=>Paint();
            rail.Children.Add(slot);
        }
        Nav("rows",L("القائمة","Menu"),()=>{collapsed=!collapsed;RefreshRail();});
        Group(L("مساحة العمل","WORKSPACE"));
        Nav("house",Label("home"),()=>Go("home"),()=>page=="home"&&detail=="");
        Group(L("التصوير والمونتاج","CAPTURE & STUDIO"));
        Nav("video-camera",L("التصوير","Capture"),()=>Access("capture"));
        Nav("scissors",L("المونتاج","Studio"),()=>Access("studio"));
        Nav("image",L("المعرض","Gallery"),()=>Access("clips"));
        Group(L("الوسائط","MEDIA"));
        Nav("monitor-play",L("المشغّل","Player"),()=>Owner.Section("player"));
        foreach(var (key,icon) in new[]{("library","stack"),("anime","sparkle"),("movies","film-strip"),("series","video"),("favorites","star"),("history","clock-counter-clockwise")})
            Nav(icon,Label(key),()=>Go(key),()=>page==key||key=="library"&&page is "new" or "all" or "extras" or "local" or "continue" or "later" or "unmatched" or "unwatched");
        Group(L("عام","GENERAL"));
        Nav("gear-six",L("الإعدادات","Settings"),()=>Go("sources"),()=>page=="sources");
        Nav("user-circle",L("عن UTA","About"),()=>Owner.Section("about"));
        Nav("sign-out",L("إنهاء ","Exit ")+AppInfo.Name,()=>Owner.Section("exit"));
    }
    internal static string[] OrderHome(IEnumerable<string>? saved)
    {
        string[] keys=["capture","quick","continue","new","later"];
        return (saved??[]).Where(keys.Contains).Concat(keys).Distinct().ToArray();
    }

    void HomeOrderControls()
    {
        var settings=db.Options;
        var order=OrderHome(settings.HomeOrder);
        var panel=new StackPanel{Margin=new(0,4,0,4)};
        for(int i=0;i<order.Length;i++)
        {
            int index=i;
            void Move(int direction)
            {
                int next=index+direction;
                (order[index],order[next])=(order[next],order[index]);
                settings.HomeOrder=order;
                db.Put("main",settings);
                Render();
            }
            var line=new WrapPanel{Margin=new(2,2,2,2)};
            var up=Btn("↑",()=>Move(-1));up.IsEnabled=i>0;up.ToolTip=L("لأعلى","Move up");
            var down=Btn("↓",()=>Move(1));down.IsEnabled=i<order.Length-1;down.ToolTip=L("لأسفل","Move down");
            string label=order[i] switch{"capture"=>L("التصوير والمونتاج","Capture & Studio"),"quick"=>L("وصول سريع","Quick actions"),_=>Label(order[i])};
            line.Children.Add(up);
            line.Children.Add(down);
            line.Children.Add(T(label));
            panel.Children.Add(line);
        }
        body.Children.Add(new Expander{
            Header=L("ترتيب الصفحة الرئيسية","Home layout"),
            Foreground=B("#E5EAF1"),
            Content=panel,
            IsExpanded=false,
            Margin=new(6,10,6,4)
        });
    }

    void Home()
    {
        var header=new DockPanel{Margin=new(6,4,5,14)};
        var order=OrderHome(db.Options.HomeOrder);
        var quick=new WrapPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Right};
        quick.Children.Add(IconAction("folder-open",L("فتح ملف","Open file"),()=>Owner.Section("file")));
        quick.Children.Add(IconAction("stack",L("إضافة مجلد","Add folder"),()=>FolderMenu()));
        quick.Children.Add(IconAction("scissors",L("فتح المونتاج","Open Studio"),()=>Access("studio")));
        bool compact=order[0]=="capture"&&order[1]=="quick";
        if(compact){DockPanel.SetDock(quick,Dock.Right);header.Children.Add(quick);}
        var banner=new StackPanel{Orientation=Orientation.Horizontal};
        banner.Children.Add(new Image{Source=Genesis.Logo,Height=44,Margin=new(4,0,9,0),FlowDirection=FlowDirection.LeftToRight});
        var heading=new StackPanel();
        heading.Children.Add(T(Label("home"),26,"#F2F3F5",true));
        var motto=T("Every moment has a rhythm.",14,muted);
        motto.FlowDirection=FlowDirection.LeftToRight;motto.Margin=new(8,0,8,4);
        heading.Children.Add(motto);
        banner.Children.Add(heading);header.Children.Add(banner);body.Children.Add(header);
        GenesisBanner(shows.Values.Where(InContinue).OrderByDescending(LastContinue).FirstOrDefault());
        if(compact)
        {
            void Fit()=>DockPanel.SetDock(quick,header.ActualWidth<725?Dock.Bottom:Dock.Right);
            header.SizeChanged+=(_,_)=>Fit();
            DockPanel.SetDock(quick,Dock.Bottom);
        }
        void CaptureCard()
        {
            var capture=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            var line=new DockPanel();
            var controls=new WrapPanel();
            controls.Children.Add(IconAction("film-strip",L("حفظ لقطة","Save clip"),()=>Command("save"),true));
            controls.Children.Add(IconAction("video-camera",L("تسجيل","Record"),()=>Command("record")));
            DockPanel.SetDock(controls,Dock.Right);line.Children.Add(controls);
            captureState=T("…",14,"#E1E6EB");capture.Children.Add(captureState);
            lastClip=T("",13,muted);lastClip.Cursor=Cursors.Hand;lastClip.MouseLeftButtonUp+=(_,_)=>{if(clip!=null && File.Exists(clip))Owner.Play(new([clip]));};
            lastClip.TextWrapping=TextWrapping.NoWrap;lastClip.TextTrimming=TextTrimming.CharacterEllipsis;
            capture.Children.Add(lastClip);line.Children.Add(capture);
            var status=Tile(line,"#1B1D22");status.Padding=new(12,6,10,6);body.Children.Add(status);
            ReadCapture();pulse.Start();
        }
        foreach(string section in order)
        {
            switch(section)
            {
                case "capture":CaptureCard();break;
                case "quick":
                    if(!compact){quick.HorizontalAlignment=HorizontalAlignment.Left;body.Children.Add(quick);}
                    break;
                case "continue":
                    Shelf("continue",shows.Values.Where(InContinue).OrderByDescending(LastContinue));
                    break;
                case "new":Shelf("new",shows.Values.OrderByDescending(a=>a.Max(x=>x.Added)));break;
                case "later":Shelf("later",shows.Values.Where(a=>For(a).Later).OrderBy(TitleOf));break;
            }
        }
        if(shows.Count==0)
        {
            var welcome=new StackPanel();
            welcome.Children.Add(T(L("ابدأ بإضافة مجلد الوسائط","Start by adding a media folder"),18,"#F2F3F5",true));
            welcome.Children.Add(T(L("اختر مجلد الأنمي أو الأفلام أو المسلسلات، وسيقوم UTA بتنظيمه تلقائيًا دون نقل ملفاتك.","Pick your anime, movies, or shows folder. UTA organizes everything without moving your files."),14,muted));
            var startActions=new WrapPanel{Margin=new(0,10,0,0)};
            startActions.Children.Add(OutlinedAction("plus",L("إضافة مجلد وسائط","Add media folder"),()=>FolderMenu()));
            startActions.Children.Add(IconAction("folder-open",L("فتح فيديو مباشرة","Open a video directly"),()=>Owner.Section("file")));
            welcome.Children.Add(startActions);
            var card=Tile(welcome,"#1B1D22");
            card.Padding=new(18,16,18,16);
            body.Children.Add(card);
        }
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
            if(lastClip!=null)lastClip.Visibility=clip==null?Visibility.Collapsed:Visibility.Visible;
            if(lastClip!=null)lastClip.Text=L("آخر لقطة    ","Last clip    ")+(clip==null?"—":Path.GetFileName(clip));
        }catch(Exception){captureState.Text=L("تعذّر قراءة حالة الالتقاط","Capture status unavailable");}
        finally{reading=false;}
    }
    async void Command(string name)
    {
        try{
            if(!Running(AppInfo.EngineMutex))
            {
                settingsGroup=5;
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
        var label=L("عرض الكل","See all");
        var link=new StackPanel{Orientation=Orientation.Horizontal};
        link.Children.Add(new TextBlock{Text=label,FontSize=13,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
        link.Children.Add(new PhIcon{Kind="caret-right",Mirrors=true,Size=13,Margin=new(5,1,0,0),VerticalAlignment=VerticalAlignment.Center});
        var all=Btn(link,()=>Go(tab));all.Background=Brushes.Transparent;all.Foreground=B("#FF99B0");
        all.Padding=new(10,6,8,6);
        System.Windows.Automation.AutomationProperties.SetName(all,label);
        var heading=new DockPanel{Margin=new(2,8,2,0)};
        DockPanel.SetDock(all,Dock.Right);heading.Children.Add(all);
        heading.Children.Add(T(Label(tab),20,"#FFFFFF",true));body.Children.Add(heading);
        Cards(items,true,tab=="continue");
    }
    readonly SemaphoreSlim frames=new(1,1);
    readonly Dictionary<(string,long),BitmapSource> previews=[];
    internal static BitmapSource? ReadPreview(string path,double seconds)
    {
        using var grab=new Engine.Share.FrameGrabber(path);
        double first=seconds>0?Math.Min(seconds*.18,55):5;
        foreach(double time in new[]{first,seconds>0?Math.Min(seconds*.35,95):18,0})
        {
            var image=grab.Grab(time,320,exact:false)?.ToBitmap();
            if(image==null||Blank(image))continue;
            image.Freeze();
            return image;
        }
        return null;
    }
    void LocalArt(Border tile,Asset item,bool episode=false,bool landscape=false)
    {
        var fallback=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        fallback.Children.Add(new PhIcon{Kind="film-strip",Size=25,Foreground=B("#C59BAE"),HorizontalAlignment=HorizontalAlignment.Center});
        if(!episode&&(tile.Width>80||double.IsNaN(tile.Width)))fallback.Children.Add(T(L("صورة غير متاحة","Artwork unavailable"),11,muted));
        void Unavailable()
        {
            tile.Background=landscape?Glass.Surface:Glass.Card;
            tile.Child=landscape?null:fallback;
        }
        if(Owner.Testing||GameMode.Busy){Unavailable();return;}
        tile.Background=episode||landscape?LandscapeSkeleton:Placeholder;
        tile.Child=null;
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
                                return ReadPreview(item.Path,item.Seconds);
                            },lifetime.Token);
                            if(image==null)return;
                            if(previews.Count>=48)previews.Remove(previews.Keys.First());
                            previews[key]=image;
                            await Task.Delay(220,lifetime.Token);
                        }
                    }finally{frames.Release();}
                }
                if(!tile.IsVisible)return;
                var art=new ImageBrush(image){Stretch=Stretch.UniformToFill,RelativeTransform=arabic()?new ScaleTransform(-1,1,.5,.5):Transform.Identity};
                ShowArt(tile,art);
                tile.Child=episode||landscape?null:new Border{Background=B("#CE050B19"),VerticalAlignment=VerticalAlignment.Bottom,Child=T(L("صورة محلية","Local thumbnail"),11)};
            }catch(OperationCanceledException){}
            catch(Exception ex){if(!ending)Player.AppLog.Write(db.Folder,ex.Message);}
            finally{if(!ending&&tile.Background is DrawingBrush)Unavailable();}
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
