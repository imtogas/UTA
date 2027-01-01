using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using UTA.Player;
using Microsoft.Win32;

namespace UTA.Library;

internal sealed partial class Hub:UserControl
{
    readonly Catalog db;
    readonly ViewingHistory viewing;
    readonly LibraryIndex index;
    readonly Func<bool> arabic;
    readonly Action<string[],string,QueuePlan> launch;
    readonly CancellationTokenSource lifetime=new();
    readonly StackPanel rail=new(){Width=192,Margin=new(10,20,10,24)};
    readonly StackPanel settingsRail=new(){Width=192,Margin=new(7)};
    readonly ScrollViewer settingsNav=new(){VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    readonly Border settingsGlass;
    readonly TextBox search=new(){Height=36,Foreground=B("#FFFFFF"),Background=B(panel),Padding=new(32,5,30,5)};
    readonly TextBlock searchHint=new(){Foreground=B("#8C93A0"),Margin=new(34,0,30,0),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,IsHitTestVisible=false};
    readonly Button clearSearch;
    readonly DispatcherTimer updates=new(){Interval=TimeSpan.FromMilliseconds(380)};
    readonly DispatcherTimer filter=new(){Interval=TimeSpan.FromMilliseconds(220)};
    readonly WrapPanel lookupBar=new(){Margin=new(22,14,16,4)};
    readonly TextBlock metadataState=new(){Margin=new(5,5,8,5),Foreground=B(muted)};
    readonly TextBlock status=new(){Margin=new(14,8,14,8),TextWrapping=TextWrapping.Wrap,Foreground=B(mint)};
    const string navy="#101114",panel="#202328",mint="#65DFB2",muted="#ADB2BD";
    static SolidColorBrush B(string code)=>Ui.Genesis.Brush(code);
    string L(string ar,string en)=>arabic()?ar:en;
    string page="home",detail="",rootFilter="",genre="";
    int limit=40;
    bool ending,dirty=true;
    Asset[] assets=[];
    Dictionary<string,Work> works=[];
    Dictionary<string,Viewed> views=[];
    Matcher matcher=new([]);
    Dictionary<string,Asset[]> shows=[];
    readonly PlayerWindow Owner;
    readonly Border navigationGlass;
    internal Hub(PlayerWindow player,string folder,Func<bool> language,Action<string[],string,QueuePlan> play)
    {
        Owner=player;Visibility=Visibility.Collapsed;
        arabic=language;launch=play;Background=B(navy);Foreground=Brushes.White;
        FontFamily=Owner.FontFamily;FontSize=15;
        var layout=new DockPanel();
        var layers=new Grid();
        layers.Children.Add(layout);
        layers.Children.Add(toast);
        Content=new Border{Background=Ui.Glass.Backdrop,Child=layers};
        toastTimer.Tick+=(_,_)=>DismissToast();
        var chrome=Chrome();DockPanel.SetDock(chrome,Dock.Top);layout.Children.Add(chrome);
        var railLayout=new Grid{Children={railGlass,rail}};
        var nav=new ScrollViewer{Content=railLayout,Background=Brushes.Transparent,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        navigationGlass=Ui.Glass.Panel(nav,new(0),19);
        navigationGlass.Margin=new(7,6,4,8);
        DockPanel.SetDock(navigationGlass,Dock.Left);layout.Children.Add(navigationGlass);
        SizeChanged+=(_,_)=>{if(page=="sources")FitSettingsRail();};
        settingsNav.Content=settingsRail;settingsNav.Background=Brushes.Transparent;
        settingsGlass=Ui.Glass.Group(settingsNav);
        settingsGlass.Padding=new(0,4,0,4);settingsGlass.Margin=new(6,6,0,8);
        settingsGlass.VerticalAlignment=VerticalAlignment.Top;
        settingsGlass.Visibility=Visibility.Collapsed;
        DockPanel.SetDock(settingsGlass,Dock.Left);layout.Children.Add(settingsGlass);
        var top=lookupBar;
        DockPanel.SetDock(top,Dock.Top);layout.Children.Add(top);
        top.Children.Add(section);
        clearSearch=Btn(new Ui.PhIcon{Kind="x",Size=14,Foreground=B(muted)},()=>{search.Clear();filter.Stop();Render();search.Focus();});
        clearSearch.Background=Brushes.Transparent;clearSearch.Padding=new(6,4,6,4);clearSearch.Margin=new(0,0,2,0);
        clearSearch.HorizontalAlignment=HorizontalAlignment.Right;clearSearch.VerticalAlignment=VerticalAlignment.Center;
        clearSearch.Visibility=Visibility.Collapsed;clearSearch.Focusable=false;
        var searchWrap=new Grid{Width=260,Height=36,Margin=new(6,0,6,0)};
        searchWrap.Children.Add(search);
        searchWrap.Children.Add(new Ui.PhIcon{Kind="magnifying-glass",Size=16,Foreground=B(muted),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,Margin=new(10,0,10,0),IsHitTestVisible=false});
        searchWrap.Children.Add(searchHint);
        searchWrap.Children.Add(clearSearch);
        top.Children.Add(searchWrap);
        top.Children.Add(actions);
        top.Children.Add(metadataState);top.Children.Add(status);
        metadataPulse.Tick+=(_,_)=>{
            if(waitingForMetadata is {} key)
            {
                if(Volatile.Read(ref Metadata.ActiveShow)==key)return;
                waitingForMetadata=null;
                metadataPulse.Stop();
                if(ShowingDetail&&detail==key)
                {
                    var offset=detailScroll.VerticalOffset;
                    Reload();RestoreScroll(offset);
                }
                return;
            }
            MetadataStatus();
        };
        layout.Children.Add(CinematicStage());
        db=new Catalog(folder);
        viewing=new(db,folder);viewing.Migrate();
        tokenStore=new MetadataToken(folder);
        if(Metadata.Token=="" && tokenStore.Stored)
            try{Metadata.Token=tokenStore.Read();}
            catch{credentialMessage=L("تعذر فتح الرمز المحفوظ. أدخله مجددًا.","Saved token could not be read. Enter it again.");}
        updates.Tick+=(_,_)=>{
            updates.Stop();
            if(ending||!dirty||!IsVisible||detail!=""||page=="sources"&&settingsGroup!=2)return;
            var offset=scroll.VerticalOffset;
            try{Reload();RestoreScroll(offset);}
            catch(Exception e){Notify(e.Message,true);AppLog.Write(db.Folder,e.Message);}
        };
        index=new(db,()=>Dispatcher.BeginInvoke(()=>{
            if(ending)return;
            dirty=true;
            if(IsVisible&&!updates.IsEnabled)updates.Start();
        }),()=>Owner.LibrarySuspended);
        if(db.Options.Roots.Count>0)index.Watch();
        search.TextChanged+=(_,_)=>{SyncSearchUi();filter.Stop();filter.Start();};
        filter.Tick+=(_,_)=>{filter.Stop();if(search.Text!="" && (page is "sources" or "home"||detail!="")){detail="";page="all";}Render();};
        IsVisibleChanged+=(_,_)=>{if(!IsVisible){DismissToast();lastScene=null;Owner.EndEmbeddedSettings();pulse.Stop();metadataPulse.Stop();CloseHover();SetDetails(false);body.Children.Clear();}};
        pulse.Tick+=(_,_)=>ReadCapture();
    }
    internal void Hide(){Visibility=Visibility.Collapsed;Owner.Focus();}
    internal TextBox SearchInput=>search;
    internal TextBlock SearchPlaceholder=>searchHint;
    internal Button SearchClearButton=>clearSearch;
    void SyncSearchUi()
    {
        searchHint.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
        clearSearch.Visibility=search.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
    }
    internal bool FocusSearch()
    {
        if(page=="home"&&detail=="")Go("all");
        if(lookupBar.Visibility!=Visibility.Visible)return false;
        search.Focus();
        search.SelectAll();
        return true;
    }
    internal bool EscapeSearch()
    {
        if(hoverLayer.Children.Count>0){CloseHover();return true;}
        if(!search.IsKeyboardFocused||search.Text.Length==0)return false;
        search.Clear();
        filter.Stop();
        Render();
        return true;
    }
    internal void ShowHome()
    {
        if(IsVisible && page=="home" && detail=="" && !dirty && body.Children.Count>0)
        {scroll.ScrollToTop();return;}
        if(IsVisible&&page!="home")Owner.Remember();
        Open("home");
    }
    internal void Open(string? target=null)
    {
        if(target!=null){detail="";page=target;selected=null;ClearFilters();order="";}
        DismissToast();
        ((Border)Content).Child.SetValue(FlowDirectionProperty,arabic()?FlowDirection.RightToLeft:FlowDirection.LeftToRight);
        search.ToolTip=L("ابحث بالاسم أو التصنيف أو اسم الملف","Search by title, genre or filename");
        searchHint.Text=L("بحث في المكتبة…","Search library…");
        clearSearch.ToolTip=L("مسح البحث","Clear search");
        SyncSearchUi();
        Visibility=Visibility.Visible;rendering=true;try{Reload();}finally{rendering=false;}
        RestoreScroll(target==null?location:0);
    }
    public void Shutdown(){ending=true;CloseHover();previews.Clear();images.Clear();updates.Stop();filter.Stop();pulse.Stop();metadataPulse.Stop();lifetime.Cancel();index.Dispose();db.Dispose();}
    internal QueuePlan? Direct(string[] files)
    {
        if(files.Length==0 || db.Get<Asset>(files[0]) is not {} item || item.Kind=="subs" || !db.Options.Roots.Any(r=>r.Path==item.Root))return null;
        if(dirty || assets.Length==0)Reload();
        if(assets.FirstOrDefault(x=>x.Path==item.Path) is not {} resolved || !shows.TryGetValue(resolved.Show,out var a))return null;
        var chosen=files.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new(db,db.For(resolved.Show),matcher,a.Where(f=>chosen.Contains(f.Path)).ToDictionary(f=>f.Path,StringComparer.OrdinalIgnoreCase),db.Options.Threshold);
    }
    void Reload()
    {
        try{assets=db.Recognized();}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            status.Text=e.Message;AppLog.Write(db.Folder,e.Message);
            if(IsVisible||rendering)Render();
            return;
        }
        works=db.All<Work>();views=db.All<Viewed>();history=db.All<WatchEvent>();
        matcher=new(assets,db.Options.Roots);
        shows=assets.Where(x=>x.Kind!="subs").GroupBy(a=>a.Show).ToDictionary(g=>g.Key,g=>g.OrderBy(a=>a.Name.Part=="Extra").ThenBy(a=>a.Name.Season==0?int.MaxValue:a.Name.Season).ThenBy(a=>a.Name.Episode).ThenByDescending(a=>a.Height).ThenByDescending(a=>a.Size).ToArray());
        dirty=false;
        status.Text=index.Error!=""?index.Error:assets.Any(a=>a.Kind=="subs")?assets.Count(a=>a.Kind=="subs")+" "+L("ترجمة","subtitles"):"";
        if(IsVisible || rendering)Render();
    }
    bool rendering;
    static TextBlock T(string value,double size=14,string color="#FFFFFF",bool bold=false)=>new(){Text=value,FontSize=size,Foreground=B(color),TextWrapping=TextWrapping.Wrap,
        VerticalAlignment=VerticalAlignment.Center,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Margin=new(8,5,8,5)};
    static Button Btn(object content,Action action,bool active=false)
    {
        var b=new Button{Content=content,Cursor=Cursors.Hand,Foreground=B(active?navy:"#F2F7FF"),Background=active?B(mint):Ui.Glass.Inset,
            BorderThickness=new(0),Padding=new(14,8,14,8),Margin=new(4),HorizontalContentAlignment=HorizontalAlignment.Left};
        b.Click+=(_,_)=>{try{action();}catch(Exception ex){WorkspaceDialog.Show(Window.GetWindow(b),ex.Message,b.FlowDirection==FlowDirection.RightToLeft,false);}};
        return b;
    }
    static Border Tile(UIElement content,string color=panel)=>new(){Child=content,
        Background=color==panel||color=="#1B1D22"?Ui.Glass.Surface:B(color),
        BorderBrush=Ui.Glass.Edge,BorderThickness=new(1),CornerRadius=new(15),
        Padding=new(12),Margin=new(4,5,4,7),ClipToBounds=true};
    WrapPanel Row(params UIElement[] children){var row=new WrapPanel();foreach(var c in children)row.Children.Add(c);body.Children.Add(row);return row;}
    void Say(string s,double size=14,string color=muted)=>body.Children.Add(T(s,size,color,size>=18));
    string? Ask(string label,string initial="")
    {
        var win=new Window{Owner=Owner,Title="UTA",SizeToContent=SizeToContent.Height,Width=480,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Background=Ui.Glass.Popup,Foreground=Brushes.White,FlowDirection=body.FlowDirection,ResizeMode=ResizeMode.NoResize};
        var p=new StackPanel{Margin=new(24)};win.Content=p;win.FontFamily=Owner.FontFamily;
        win.Resources[typeof(Button)]=Owner.FindResource(typeof(Button));
        win.Resources[typeof(TextBox)]=Owner.FindResource(typeof(TextBox));
        p.Children.Add(T(label,16));
        var text=new TextBox{Text=initial,Margin=new(5),Padding=new(9)};p.Children.Add(text);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new(0,12,0,0)};
        var cancel=Btn(L("إلغاء","Cancel"),()=>win.DialogResult=false);cancel.IsCancel=true;cancel.MinWidth=90;
        var ok=Btn(L("حفظ","Save"),()=>win.DialogResult=true,true);ok.IsDefault=true;ok.MinWidth=90;
        buttons.Children.Add(cancel);buttons.Children.Add(ok);
        p.Children.Add(buttons);
        win.Loaded+=(_,_)=>{text.Focus();text.SelectAll();};
        return WorkspaceDialog.Present(win)==true?text.Text.Trim():null;
    }
    bool Confirm(string s)=>WorkspaceDialog.Show(Owner,s,arabic());
    static string? PickFolder(){var d=new OpenFolderDialog();return d.ShowDialog()==true?d.FolderName:null;}
    static string? PickFile(string filter){var d=new OpenFileDialog{Filter=filter};return d.ShowDialog()==true?d.FileName:null;}
    void Go(string tab,string root="")
    {
        if(page==tab && page!="sources" && detail=="" && rootFilter==root && !dirty && !filtered && search.Text=="" && order=="" && limit==40)
        {scroll.ScrollToTop();return;}
        if(page!=tab||detail!=""||rootFilter!=root)Owner.Remember();
        ClearFilters();order="";selected=null;detail="";page=tab;rootFilter=root;limit=40;browseScroll.ScrollToTop();
        if(dirty)Reload();else Render();
    }
    int listLimit=40;
    void ShowTitle(string key){if(detail!=key)Owner.Remember();if(detail==""){previous=browseScroll.VerticalOffset;listLimit=limit;}selected=null;detail=key;limit=40;detailScroll.ScrollToTop();if(dirty)Reload();else Render();}
    string Label(string kind)=>kind switch{
        "later"=>L("للمشاهدة لاحقًا","Watch later"),"home"=>L("الرئيسية","Home"),"continue"=>L("أكمل المشاهدة","Continue watching"),"anime"=>L("أنمي","Anime"),"movies"=>L("أفلام","Movies"),
        "series"=>L("مسلسلات","TV shows"),"new"=>L("أضيف مؤخرًا","Recently added"),"favorites"=>L("المفضلة","Favorites"),
        "history"=>L("سجل المشاهدة","Watch history"),"unwatched"=>L("لم أشاهده","Unwatched"),"all"=>L("كل الفيديوهات","All videos"),
        "sources"=>L("المجلدات والإعدادات","Folders & settings"),"local"=>L("فيديو محلي","Local videos"),"subs"=>L("ترجمات","Subtitles"),
        "library"=>L("المكتبة","Library"),"extras"=>L("إضافات","Extras"),"unmatched"=>L("غير مطابق","Unmatched"),
        "watched"=>L("شاهدتها","Watched"),"arabic"=>L("ترجمة عربية","Arabic subtitles"),"title"=>L("العنوان","Title"),"year"=>L("السنة","Year"),
        "auto"=>L("اكتشاف تلقائي","Auto detect"),_=>kind};
    (string,string,int?,int)? lastScene;
    string? waitingForMetadata;
    void Render()
    {
        waitingForMetadata=null;
        CloseHover();
        if(detail!=""&&!shows.ContainsKey(detail))detail="";
        SetDetails(detail!=""&&page!="sources");
        var scene=(page,detail,selected,page=="sources"?settingsGroup*10+playerSettingsTab:-1);
        if(lastScene!=scene){DismissToast();Owner.Reveal(scroll);}
        lastScene=scene;
        body.MaxWidth=double.PositiveInfinity;body.HorizontalAlignment=HorizontalAlignment.Stretch;
        pulse.Stop();Owner.EndEmbeddedSettings();body.Children.Clear();RefreshRail();
        settingsGlass.Visibility=page=="sources"?Visibility.Visible:Visibility.Collapsed;
        if(page!="sources")settingsNav.ScrollToTop();
        lookupBar.Visibility=detail!="" || page is "sources" or "home"?Visibility.Collapsed:Visibility.Visible;
        metadataSectionState=null;
        if(lookupBar.Visibility==Visibility.Visible && page!="history"){MetadataStatus();metadataPulse.Start();}
        else if(page=="history"){metadataState.Text="";status.Text="";metadataPulse.Stop();}
        else metadataPulse.Stop();
        if(page=="sources"){SettingsPage();return;}
        if(detail!="" && shows.TryGetValue(detail,out var show)){Details(show);return;}
        detail="";
        if(page=="home"){Home();return;}
        var query=MediaName.Normalize(search.Text);
        var list=shows.Values.Where(a=>(rootFilter==""||a.Any(f=>f.Root==rootFilter)) && (page switch{
            "later"=>For(a).Later,"favorites"=>For(a).Favorite,"continue"=>InContinue(a),
            "history"=>a.Any(f=>history.ContainsKey(f.Path)),"unwatched"=>a.Where(x=>x.Name.Part!="Extra").GroupBy(x=>x.Name.Slot).Any(g=>!g.Any(Done)),"extras"=>a.Any(f=>f.Name.Part=="Extra"),"anime" or "series" or "movies" or "local" or "unmatched"=>a[0].Kind==page,_=>true
        })).Where(a=>query=="" || MediaName.Normalize(TitleOf(a)+" "+For(a).Data?.Genres+" "+string.Join(' ',For(a).Aliases.Concat(For(a).Data?.Names??[]))).Contains(query)
            || a.Any(x=>MediaName.Normalize(Path.GetFileName(x.Path)).Contains(query))).ToList();
        list=page switch{"new" or "library"=>list.OrderByDescending(a=>a.Max(x=>x.Added)).ToList(),"continue"=>list.OrderByDescending(LastContinue).ToList(),"history"=>list.OrderByDescending(Last).ToList(),_=>list.OrderBy(TitleOf).ToList()};
        var genres=list.SelectMany(x=>For(x).Data?.Genres.Split(" · ")??[]).Distinct().Order().ToArray();
        if(genre!="")list=list.Where(a=>For(a).Data?.Genres.Split(" · ").Contains(genre)==true).ToList();
        if(page!="history")
        {
            list=list.Where(Matches).ToList();
            list=order switch{"title"=>list.OrderBy(TitleOf).ToList(),"year"=>list.OrderByDescending(YearOf).ToList(),
                "new"=>list.OrderByDescending(a=>a.Max(x=>x.Added)).ToList(),"history"=>list.OrderByDescending(Last).ToList(),_=>list};
        }
        Toolbar(list,genres);
        if(page=="library" && !filtered && query=="" && order=="" && list.Count>0)
        {
            var recent=list.Where(InContinue).OrderByDescending(LastContinue).ToList();
            var first=recent.FirstOrDefault()??list[0];
            GenesisBanner(first);
            Shelf("continue",recent);
            Shelf("new",list);
            foreach(var kind in new[]{"anime","movies","series"})Shelf(kind,list.Where(a=>a[0].Kind==kind));
            return;
        }
        if(list.Count==0 && !filtered && query=="" && page is "library" or "anime" or "movies" or "series" or "all" or "local"
            && index.Indexing && !db.Options.Pause && !(db.Options.PauseWhileGaming && GameMode.Busy))
        {
            Say(L("جارٍ فهرسة الملفات…","Indexing media…"),15);
            body.Children.Add(SkeletonShelf(Owner.PosterWidth));
            return;
        }
        if(page=="library"&&list.Count==0&&!filtered&&query=="")GenesisBanner(null);
        if(page=="history"){ViewingPage(list);return;}
        if(list.Count==0)
        {
            bool filtered=query!=""||this.filtered;
            var message=filtered?L("لا توجد نتائج مطابقة","No matches"):page switch{
                "movies"=>L("لا توجد أفلام بعد","No movies yet"),
                "anime"=>L("لا توجد أعمال أنمي بعد","No anime yet"),
                "series"=>L("لا توجد مسلسلات بعد","No TV shows yet"),
                "later"=>L("اختر المشاهدة لاحقًا من قائمة أي عمل.","Choose Watch later from any title menu."),
                "favorites"=>L("أضف أعمالًا إلى المفضلة لتظهر هنا","Favorite a title to see it here"),
                _=>L("لا توجد أعمال هنا بعد","Nothing here yet")};
            var empty=new StackPanel{Margin=new(16,28,16,28),HorizontalAlignment=HorizontalAlignment.Center};
            empty.Children.Add(T(message,22,"#F2F3F5",true));
            if(!filtered && page is "movies" or "anime" or "series" or "library" or "all" or "local")
            {
                empty.Children.Add(T(page=="movies"?L("أضف مجلدًا لبدء بناء مكتبة أفلامك.","Add a folder to start building your movie library."):L("أضف مجلدًا، وستبقى ملفاتك في مكانها.","Add a folder. Your files stay in place."),15,muted));
                var buttons=new WrapPanel();
                buttons.Children.Add(Btn(page switch{"movies"=>L("إضافة مجلد أفلام","Add Movies Folder"),"anime"=>L("إضافة مجلد أنمي","Add Anime Folder"),"series"=>L("إضافة مجلد مسلسلات","Add TV Shows Folder"),_=>L("إضافة مجلد","Add folder")},()=>FolderMenu(page),true));
                buttons.Children.Add(Btn(L("إعدادات المكتبة","Library settings"),()=>{settingsGroup=2;Go("sources");}));
                empty.Children.Add(buttons);
            }
            body.Children.Add(Tile(empty));
        }
        Cards(list.Take(limit),resume:page=="continue");
        if(list.Count>limit)More();
    }
    void More()=>Row(Btn(L("عرض المزيد","Show more"),()=>{limit+=40;Render();}));
    Work For(Asset[] a)=>works.TryGetValue(a[0].Show,out var w)?w:works[a[0].Show]=new();
    string TitleOf(Asset[] a)=>For(a).Title!=""?For(a).Title:For(a).Data?.Title??MediaName.Display(a[0].Name.Title);
    Viewed? View(Asset a)=>views.GetValueOrDefault(a.Path);
    bool Done(Asset a)=>View(a)?.Done==true;
    bool Started(Asset a)=>View(a) is {Seconds:>0} or {Done:true};
    DateTime Last(Asset[] a)=>a.Max(x=>View(x)?.Last??default);
    void Cards(IEnumerable<Asset[]> list,bool horizontal=false,bool resume=false)
    {
        Panel row;
        ScrollViewer? strip=null;
        if(horizontal)
        {
            row=new StackPanel{Orientation=Orientation.Horizontal};
            strip=new ScrollViewer{Content=row,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto};
            strip.PreviewMouseWheel+=(_,e)=>{
                if(Keyboard.Modifiers!=ModifierKeys.Shift||strip.ScrollableWidth<=0)return;
                strip.ScrollToHorizontalOffset(strip.HorizontalOffset-e.Delta*1.6);
                e.Handled=true;
            };
            body.Children.Add(strip);
        }
        else row=Row();
        foreach(var a in list)
        {
            var w=For(a);string title=TitleOf(a);
            var p=new StackPanel{Width=Owner.PosterWidth};
            var b=new Border{Height=Owner.PosterWidth*1.5,CornerRadius=new(12),Background=resume?LandscapeSkeleton:Placeholder};
            if(!resume){if(strip!=null)LoadOnApproach(b,a,strip);else LoadCover(b,a);}
            if(!resume){PosterHover(b);WirePoster(b,a);}
            if(resume)
            {
                if(ResumeTarget(a,View) is not {} current)continue;
                if(strip!=null)LoadOnApproach(b,a,strip,current);else LoadLandscape(b,a,current);
                row.Children.Add(ResumeCard(a,current,b));
                continue;
            }
            p.Children.Add(b);
            var text=T(title,15,"#FFFFFF",true);text.Height=22;text.TextWrapping=TextWrapping.NoWrap;text.Margin=new(3,8,3,1);text.TextTrimming=TextTrimming.CharacterEllipsis;p.Children.Add(text);
            int total=a.Where(x=>x.Name.Part!="Extra").DistinctBy(x=>x.Name.Slot).Count(),done=a.Where(x=>x.Name.Part!="Extra" && Done(x)).DistinctBy(x=>x.Name.Slot).Count();
            total=Math.Max(1,total);
            string meta=(w.Data?.Year??(a[0].Name.Year>0?a[0].Name.Year.ToString():Label(a[0].Kind)))+"   ·   "+(total>1?$"{done} / {total}":a[0].Quality)+(Metadata.Rating(w.Data?.Rating) is {} rating?"   ★ "+rating:"");
            var caption=T(meta,13,muted);caption.TextWrapping=TextWrapping.NoWrap;caption.TextTrimming=TextTrimming.CharacterEllipsis;caption.ToolTip=meta;caption.Margin=new(3,2,3,5);p.Children.Add(caption);
            var last=a.MaxBy(x=>View(x)?.Last)??a[0];
            var v=View(last);
            if(v?.Seconds>0 || done>0)p.Children.Add(WatchLine("poster",last.Path,v?.Duration>0?v.Seconds/v.Duration:(double)done/total));
            var btn=Btn(p,()=>OpenPoster(b,a[0].Show));btn.Padding=new(7);btn.Background=Brushes.Transparent;var reason=Description(w.Issue);
            if(reason!=""&&w.Poster=="")p.Children.Add(T(L("راجع بيانات العمل","Review title details"),11,muted));
            btn.ToolTip=reason==""?title:title+"\n"+reason;
            var tile=new Grid{VerticalAlignment=VerticalAlignment.Top};tile.Children.Add(btn);
            var options=AttachTitleMenu(tile,a);
            options.VerticalAlignment=VerticalAlignment.Top;options.HorizontalAlignment=HorizontalAlignment.Right;
            options.Margin=new(17);options.Padding=new(8,2,8,4);
            if(w.Favorite)tile.Children.Add(new TextBlock{Text="★",FontSize=20,Foreground=B(mint),Margin=new(16),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,IsHitTestVisible=false});
            tile.Children.Add(options);row.Children.Add(tile);
        }
    }
    void Hero(Asset[] a)
    {
        var w=For(a);var d=w.Data;
        var p=new StackPanel{Margin=new(14),MaxWidth=570,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
        p.Children.Add(T(TitleOf(a),36,"#FFFFFF",true));
        int count=a.Where(f=>f.Name.Part!="Extra").DistinctBy(f=>f.Name.Slot).Count();
        string facts=string.Join("    ·    ",new[]{Label(a[0].Kind),count>1?count+L(" حلقة"," episodes"):"",
            d?.Year??(a[0].Name.Year>0?a[0].Name.Year.ToString():""),Metadata.Rating(d?.Rating) is {} rating?"★ "+rating:"",d?.Genres}.Where(t=>!string.IsNullOrWhiteSpace(t)));
        p.Children.Add(T(facts,15,"#C2CFDC"));
        if(d!=null)
        {
            var desc=T(d.Description,15,"#EDF5FF");if(d.Description.All(c=>c<'\u0600'||c>'\u06FF'))desc.FlowDirection=FlowDirection.LeftToRight;desc.MaxHeight=90;desc.TextTrimming=TextTrimming.CharacterEllipsis;p.Children.Add(desc);
        }
        else if(ShowingDetail&&Volatile.Read(ref Metadata.ActiveShow)==a[0].Show)
        {
            p.Children.Add(LoadingLines());
            waitingForMetadata=a[0].Show;
            metadataPulse.Start();
        }
        var actions=new WrapPanel{Margin=new(0,9,0,0)};
        var rule=new Border{Height=3,Width=43,Margin=new(8,0,8,10),Background=B(mint),
            CornerRadius=new(2),HorizontalAlignment=HorizontalAlignment.Left};
        p.Children.Insert(0,rule);
        var start=IconAction("play",InContinue(a)?L("أكمل المشاهدة","Continue watching"):L("تشغيل","Play"),()=>Play(a,null),true);
        start.Padding=new(18,11,18,11);actions.Children.Add(start);
        var favorite=Btn(new Ui.PhIcon{Kind="heart",Size=20,Foreground=B(w.Favorite?mint:"#DCEDF5")},()=>{w.Favorite=!w.Favorite;Save(a);});
        favorite.ToolTip=w.Favorite?L("إزالة من المفضلة","Remove from favorites"):L("إضافة إلى المفضلة","Add to favorites");
        favorite.Background=B(w.Favorite?"#164337":"#25303D");actions.Children.Add(favorite);
        if(detail=="")actions.Children.Add(Btn(L("التفاصيل والحلقات","Details & episodes"),()=>ShowTitle(a[0].Show)));
        actions.Children.Add(AttachTitleMenu(p,a));
        p.Children.Add(actions);
        var dock=new DockPanel();
        var cover=new Border{Width=detail==""?124:148,Height=detail==""?186:222,Margin=new(10),CornerRadius=new(10),Background=B(panel)};
        dock.Children.Add(cover);dock.Children.Add(p);
        var poster=Tile(dock,panel);
        if(ShowingDetail)detailBanner=poster;
        poster.Padding=new(0);
        poster.BorderThickness=new(1);
        poster.BorderBrush=Ui.Glass.Edge;
        poster.CornerRadius=new(14);
        poster.Child=null;
        var shade=new LinearGradientBrush{StartPoint=new(0,0),EndPoint=new(1,.2)};
        shade.GradientStops.Add(new(Color.FromArgb(250,16,17,20),0));
        shade.GradientStops.Add(new(Color.FromArgb(200,16,17,20),.43));
        shade.GradientStops.Add(new(Color.FromArgb(10,16,17,20),1));
        var edge=new LinearGradientBrush(Color.FromArgb(0,16,17,20),Color.FromArgb(255,16,17,20),90);
        edge.GradientStops.Insert(1,new(Color.FromArgb(0,16,17,20),.53));
        var hero=new Grid{MinHeight=detail==""?252:320};
        hero.Children.Add(new Border{Background=shade,CornerRadius=new(12)});
        hero.Children.Add(new Border{Background=edge,CornerRadius=new(12)});
        dock.Margin=new(12);hero.Children.Add(dock);
        hero.SizeChanged+=(_,_)=>p.MaxWidth=Math.Clamp(hero.ActualWidth*.56,292,590);
        poster.Child=hero;
        bool hasPosterTone=false;
        void Tint(BitmapSource image,bool fromPoster)
        {
            if(hasPosterTone||ArtworkTone(image) is not {} tone)return;
            hasPosterTone=fromPoster;
            static byte Lift(byte channel)=>(byte)Math.Min(255,48+channel*2.6);
            var hue=Color.FromRgb(Lift(tone.R),Lift(tone.G),Lift(tone.B));
            rule.Background=new SolidColorBrush(hue);
            var glow=new LinearGradientBrush(Color.FromArgb(166,hue.R,hue.G,hue.B),
                Color.FromArgb(24,255,255,255),25);
            poster.BorderBrush=glow;
            favorite.BorderBrush=glow;
            favorite.BorderThickness=new(1);
            var middle=Color.FromArgb(204,tone.R,tone.G,tone.B);
            var start=Color.FromArgb(250,(byte)(tone.R*.6),(byte)(tone.G*.6),(byte)(tone.B*.6));
            shade.GradientStops[0].Color=start;
            shade.GradientStops[1].Color=middle;
        }
        LoadCover(cover,a,onReady:image=>Tint(image,true));
        LoadCover(poster,a,true,onReady:image=>{cover.Visibility=Visibility.Collapsed;Tint(image,false);});
        body.Children.Add(poster);
    }
}
