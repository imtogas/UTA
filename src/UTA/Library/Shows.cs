using System.Windows;
using System.Windows.Controls;
using System.Diagnostics;
using System.Windows.Media;
using UTA.Player;

namespace UTA.Library;

internal sealed partial class Hub
{
    void Save(Asset[] a){db.Put(a[0].Show,For(a));Render();}
    static bool HasArabic(Asset a)=>a.Name.Lang=="ar" || a.Embedded.Split('·').Any(s=>s.Trim().StartsWith("ar"));
    void Play(Asset[] a,Asset? from,bool includeHidden=false)
    {
        if(IsVisible)Owner.Remember();
        location=detail==""?0:scroll.VerticalOffset;
        detail=a[0].Show;
        var active=a.Where(x=>x.Name.Part!="Extra").ToArray();
        if(from?.Name.Part=="Extra"||active.Length==0)
        {
            var x=from??a[0];Hide();launch([x.Path],"general",new QueuePlan(db,For(a),matcher,new(){{x.Path,x}},db.Options.Threshold));return;
        }
        var queues=active.GroupBy(x=>x.Name.Slot).Select(g=>g.OrderByDescending(x=>View(x)?.Last).First()).ToList();
        if(from==null&&!includeHidden)from=ResumeTarget(a,View);
        from??=queues.Where(x=>(includeHidden?Started(x):CanContinue(x))&&!Done(x)).OrderByDescending(x=>View(x)?.Last).FirstOrDefault()
            ??queues.FirstOrDefault(x=>!Done(x))??queues[0];
        if(!File.Exists(from.Path)){Notify(L("الملف غير متاح","File offline"),true);return;}
        var files=queues.Where(x=>(x.Name.Part=="")== (from.Name.Part=="")).Select(x=>x.Name.Slot==from.Name.Slot?from:x).ToArray();
        var plan=new QueuePlan(db,For(a),matcher,files.ToDictionary(x=>x.Path,StringComparer.OrdinalIgnoreCase),db.Options.Threshold);
        plan.Start=Array.IndexOf(files,from);Hide();
        launch(files.Select(x=>x.Path).ToArray(),from.Kind=="local"?"general":from.Kind,plan);
    }
    void Mark(IEnumerable<Asset> a,bool done)
    {
        foreach(var f in a)viewing.Mark(f.Path,done,f.Seconds);
        Reload();
    }
    // A provider may number a standalone part from 13, or restart it from 1.
    // Only use positional indexing for a multi-season absolute list or evidence of local renumbering.
    static bool UseProviderNumbers(Episode[] episodes,IEnumerable<int> local)
    {
        if(episodes.Length==0||episodes[0].Season!=episodes[^1].Season)return false;
        return episodes[0].Number==1||local.Min()>=episodes[0].Number;
    }
    internal static Episode? Info(Asset a,Episode[] episodes,bool useNumbers)=>a.Name.Season<0?
        (useNumbers?episodes.FirstOrDefault(e=>e.Number==a.Name.Episode):episodes.ElementAtOrDefault(a.Name.Episode-1)):
        episodes.FirstOrDefault(e=>e.Season==a.Name.Season && e.Number==a.Name.Episode);
    internal static string Missing(Asset[] a,Meta? meta)
    {
        var numbers=a.Where(x=>x.Name.Episode>0 && x.Name.Part=="")
            .SelectMany(x=>Enumerable.Range(x.Name.Episode,Math.Clamp(x.Name.End-x.Name.Episode+1,1,10000))
                .Select(n=>(x.Name.Season,Number:n))).ToHashSet();
        if(numbers.Count==0)return "";
        var today=DateOnly.FromDateTime(DateTime.Now);
        var episodes=meta?.Episodes.Where(e=>e.Number>0 && e.Season>0).DistinctBy(e=>(e.Season,e.Number))
            .OrderBy(e=>e.Season).ThenBy(e=>e.Number).ToArray()??[];
        bool absolute=numbers.All(x=>x.Season<0);
        bool provider=absolute&&UseProviderNumbers(episodes,numbers.Select(n=>n.Number));
        var expected=new HashSet<(int Season,int Number)>();
        var future=new HashSet<(int Season,int Number)>();
        foreach(var season in numbers.GroupBy(x=>x.Season))
        {
            int start=season.Key<0?season.Min(x=>x.Number):1;
            int end=season.Max(x=>x.Number);
            for(int i=start;i<=Math.Min(end,start+9999);i++)expected.Add((season.Key,i));
        }
        var last=numbers.GroupBy(x=>x.Season).ToDictionary(g=>g.Key,g=>g.Max(x=>x.Number));
        for(int i=0;i<episodes.Length;i++)
        {
            var ep=episodes[i];
            var slot=absolute?(-1,provider?ep.Number:i+1):(ep.Season,ep.Number);
            if(ep.AirDate>today)future.Add(slot);
            else if(ep.AirDate!=null || meta?.Status.ToLowerInvariant() is "finished" or "ended" or "canceled" or "cancelled" || slot.Item2<=last.GetValueOrDefault(slot.Item1))
                expected.Add(slot);
        }
        if(!(provider&&episodes[0].Number>1)&&meta is {Total:>0 and <=10000,Seasons:<=1} && (meta.Status.ToLowerInvariant() is "finished" or "ended") &&
            numbers.All(x=>x.Season<=1))
            for(int i=1;i<=meta.Total;i++)expected.Add((absolute?-1:1,i));
        var gaps=expected.Except(numbers).Except(future)
            .Where(x=>x.Season<0||!numbers.Contains((-1,x.Number))||x.Season!=1)
            .OrderBy(x=>x.Season).ThenBy(x=>x.Number)
            .Select(x=>x.Season<0?"#"+x.Number:$"S{x.Season:00}E{x.Number:00}");
        var values=gaps.ToArray();
        return values.Length==0?"":values.Length+"   "+string.Join("  ",values.Take(18))+(values.Length>18?" …":"");
    }
    internal void OpenDetails(Asset[] a){body.Children.Clear();Details(a);}
    void Details(Asset[] a)
    {
        var w=For(a);var meta=w.Data;
        var edit=IconAction("pencil-simple",L("تعديل العمل","Edit title"),()=>Edit(a));edit.Background=Brushes.Transparent;
        Row(IconAction("arrow-left",Label(page),Back,mirrors:true),edit);
        Hero(a);
        if(meta?.Next(DateOnly.FromDateTime(DateTime.Now)) is {AirDate:{} date} upcoming)
            Say(L("موعد العرض المعلن","Scheduled release")+$"   ·   S{upcoming.Season:00}E{upcoming.Number:00}   ·   {date:yyyy-MM-dd}",15,mint);
        RelatedTitles(a,w);
        if(Description(w.Issue) is {Length:>0} issue)Say(issue,13,mint);
        if(meta!=null)
        {
            var about=string.Join("   ·   ",new[]{meta.Original==TitleOf(a)?"":meta.Original,meta.Status,
                meta.Seasons>0?L("المواسم ","Seasons ")+meta.Seasons:"",meta.Total>0?L("الحلقات ","Episodes ")+meta.Total:"",
                meta.Minutes>0?meta.Minutes+L(" دقيقة"," min"):""}.Where(x=>!string.IsNullOrWhiteSpace(x)));
            if(about!="")Say(about);
            if(meta.Url.StartsWith("https://kitsu.app/anime/")||meta.Url.StartsWith("https://www.tvmaze.com/")||meta.Url.StartsWith("https://www.themoviedb.org/"))
                Row(Btn(meta.Url.Contains("kitsu.app")?"Kitsu ↗":meta.Url.Contains("tvmaze")?"TVmaze  ·  CC BY-SA ↗":"TMDB ↗",()=>Visit(meta.Url)));
        }
        var extras=a.Where(x=>x.Name.Part=="Extra").ToArray();
        a=a.Where(x=>x.Name.Part!="Extra").ToArray();
        if(extras.Length>0)
        {
            var items=new StackPanel();
            foreach(var extra in extras)items.Children.Add(Btn("▶   "+Path.GetFileNameWithoutExtension(extra.Path),()=>Play(shows[extra.Show],extra)));
            body.Children.Add(new Expander{Header=Label("extras")+"    "+extras.Length,Content=items,IsExpanded=page=="extras"||a.Length==0,Margin=new(6)});
        }
        if(a.Length==0)return;
        int total=a.DistinctBy(x=>x.Name.Slot).Count(),done=a.Where(Done).DistinctBy(x=>x.Name.Slot).Count();
        if(total>1)Say(L($"المتوفر {total}     شاهدت {done}     المتبقي {total-done}",$"{total} available    ·    {done} watched    ·    {total-done} left"),14,muted);
        var missing=Missing(a,meta);
        if(missing!="")body.Children.Add(new Expander{Header=(meta?.Episodes.Count>0?L("الحلقات الناقصة   ","Missing episodes   "):L("فجوات محلية   ","Local gaps   "))+missing.Split(' ')[0],Content=T(missing,13,muted),Margin=new(6)});
        var options=db.Options;
        var hide=options.HideSpoilers;
        var episodeList=meta?.Episodes.Where(e=>e.Season>0&&e.Number>0).OrderBy(e=>e.Season).ThenBy(e=>e.Number).ToArray()??[];
        var useNumbers=UseProviderNumbers(episodeList,a.Where(x=>x.Name.Season<0).Select(x=>x.Name.Episode).DefaultIfEmpty(1));
        var seasons=a.GroupBy(x=>x.Name.Season).ToArray();
        if(seasons.Length>1){
            var tabs=Row(Btn(L("الكل","All"),()=>{selected=null;Render();},selected==null));
            foreach(var s in seasons)tabs.Children.Add(Btn(s.Key switch{-1=>L("ترقيم مطلق","Absolute"),0=>"OVA",_=>L("الموسم ","Season ")+s.Key},()=>{selected=s.Key;limit=40;Render();},selected==s.Key));
        }
        foreach(var season in seasons.Where(s=>selected==null||s.Key==selected))
        {
            int count=season.DistinctBy(x=>x.Name.Slot).Count(),seen=season.Where(Done).DistinctBy(x=>x.Name.Slot).Count();
            string head=season.Key switch{0=>"OVA · Specials",-1=>a[0].Name.Episode>0?L("ترقيم مطلق","Absolute"):L("الإصدارات","Versions"),_=>L("الموسم ","Season ")+season.Key};
            var sectionRow=new DockPanel{Margin=new(0,12,0,0)};
            var mark=Btn(seen==count?L("إلغاء المشاهدة","Set unwatched"):L("شاهدت الكل","Mark watched"),()=>Mark(season,seen!=count));
            mark.Background=Brushes.Transparent;mark.Foreground=B(muted);mark.FontSize=13;
            DockPanel.SetDock(mark,Dock.Right);sectionRow.Children.Add(mark);
            sectionRow.Children.Add(T(head+$"     {seen}/{count}",19,"#FFFFFF",true));body.Children.Add(sectionRow);
            foreach(var group in season.GroupBy(x=>x.Name.Slot).Take(limit))
            {
                var first=group.First();var info=Info(first,episodeList,useNumbers);var progress=group.OrderByDescending(x=>View(x)?.Last).First();
                var v=View(progress);bool doneItem=group.Any(Done);
                var box=new StackPanel();
                var line=new DockPanel();box.Children.Add(line);
                var img=new Border{Width=160,Height=90,CornerRadius=new(9),Background=B(panel),Margin=new(0,0,10,0)};
                line.Children.Add(img);
                line.SizeChanged+=(_,_)=>{
                    img.Width=line.ActualWidth<545?92:Math.Clamp(Math.Round(line.ActualWidth*.2),132,240);
                    img.Height=Math.Round(img.Width*9/16);
                };
                if(doneItem||!options.HideEpisodeImages)
                    EpisodeImage(img,first,doneItem||!hide?info?.Still:null);
                else img.Child=new Ui.PhIcon{Kind="eye-slash",Size=22,Foreground=B(muted),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
                var play=PlayRing(()=>Play(a,progress));DockPanel.SetDock(play,Dock.Right);line.Children.Add(play);
                var more=new StackPanel{Visibility=Visibility.Collapsed,Margin=new(0,10,0,0)};
                var expand=Btn("⋯",()=>more.Visibility=more.IsVisible?Visibility.Collapsed:Visibility.Visible);
                expand.ToolTip=L("الإصدارات والتفاصيل والترجمة","Versions, details & subtitles");expand.FontSize=20;expand.Background=Brushes.Transparent;
                DockPanel.SetDock(expand,Dock.Right);line.Children.Add(expand);
                var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};line.Children.Add(text);
                var name=first.Name.Episode>0?EpisodeLabel(first):TitleOf(a);
                if((doneItem||!hide)&&info?.Title is {Length:>0})name+="   ·   "+info.Title;
                text.Children.Add(T(name,17,"#F3F6FA",true));
                if(info!=null&&(doneItem||!hide)&&info.Summary!="")more.Children.Add(T(info.Summary,14,muted));
                more.Children.Add(Btn(doneItem?L("لم أشاهد","Mark unwatched"):L("شاهدتها","Mark watched"),()=>Mark(group,!doneItem)));
                foreach(var f in group)
                {
                    var sub=matcher.Pick(f,w);
                    bool ar=HasArabic(f)||sub?.Sub.Name.Lang=="ar";
                    var facts=string.Join("   ·   ",new[]{f.Quality=="—"?"":f.Quality,
                        f.Seconds>0?TimeSpan.FromSeconds(f.Seconds).ToString(@"hh\:mm\:ss"):"",
                        ar?L("ترجمة عربية","Arabic subtitles"):""}.Where(x=>x!=""));
                    if(f==progress)
                    {
                        if(group.Count()>1)facts+="   ·   "+group.Count()+L(" نسخ"," versions");
                        if(facts!="")text.Children.Add(T(facts,14,muted));
                        else if(info?.Minutes>0)text.Children.Add(T(info.Minutes+L(" دقيقة"," min"),14,muted));
                    }
                    var row=new WrapPanel();
                    if(group.Count()>1)row.Children.Add(IconAction("play",facts,()=>Play(a,f)));
                    string caption=sub!=null?Path.GetFileName(sub.Sub.Path)+"  ·  "+sub.Score:(w.Links.ContainsKey(f.Path)?L("يدوي","Manual"):L("مراجعة الترجمة","Review subtitles"));
                    var subBtn=Btn(new TextBlock{Text=caption,TextTrimming=TextTrimming.CharacterEllipsis},()=>Subtitles(a,f));
                    subBtn.MaxWidth=345;subBtn.ToolTip=sub?.Sub.Path;row.Children.Add(subBtn);more.Children.Add(row);
                    more.Children.Add(T(f.Path,13,muted));
                    more.Children.Add(T(string.Join("   ·   ",new[]{f.Quality,f.Codec,f.BitDepth>0?f.BitDepth+" bit":"",f.Hdr,f.Audio,f.Embedded}.Where(s=>!string.IsNullOrWhiteSpace(s))),13,muted));
                }
                if(doneItem)text.Children.Add(T(L("✓  تمت المشاهدة","✓  Watched"),13,mint,true));
                else if(v?.Seconds>0&&v.Duration>0)text.Children.Add(WatchLine("episode",progress.Path,v.Seconds/v.Duration));
                box.Children.Add(more);
                body.Children.Add(MediaRow(box));
            }
            if(count>limit)More();
        }
    }
    void EpisodeImage(Border tile,Asset file,string? url)
    {
        var scroll=this.scroll;
        void Check()
        {
            if(!tile.IsVisible || !scroll.IsAncestorOf(tile))return;
            double y=tile.TranslatePoint(new Point(),scroll).Y;
            if(y < -2*tile.ActualHeight || y>scroll.ActualHeight+tile.ActualHeight)return;
            scroll.ScrollChanged-=Scrolled;
            tile.Loaded-=LoadedTile;
            if(!string.IsNullOrWhiteSpace(url))Still(tile,url,file);
            else LocalArt(tile,file,true);
        }
        void Scrolled(object sender,ScrollChangedEventArgs args)=>Check();
        void LoadedTile(object sender,RoutedEventArgs args){scroll.ScrollChanged+=Scrolled;Check();}
        tile.Loaded+=LoadedTile;
        tile.Unloaded+=(_,_)=>scroll.ScrollChanged-=Scrolled;
    }
    async void Still(Border b,string url,Asset? fallback=null)
    {
        if(url=="")return;
        try{
            string file=Metadata.ArtPath(db,url);
            if(!File.Exists(file)&&db.Options.Online)
            {
                await Task.Delay(500,lifetime.Token);
                if(!b.IsVisible || Owner.LibrarySuspended || GameMode.Busy)return;
                file=await Metadata.Art(db,url,lifetime.Token);
            }
            if(!ending && !Owner.LibrarySuspended)LoadImage(b,[file],320,fallback,episode:fallback!=null);
        }catch(Exception e){
            if(!ending)AppLog.Write(db.Folder,e.Message);
            if(!ending&&b.IsVisible&&fallback!=null)LocalArt(b,fallback,true);
        }
    }
    internal void OpenSubtitlesReview(Asset[] a,Asset f)=>Subtitles(a,f);
    void Subtitles(Asset[] a,Asset f)
    {
        body.Children.Clear();scroll.ScrollToTop();
        var w=For(a);
        Row(Btn("‹  "+TitleOf(a),Render));
        Say(Path.GetFileName(f.Path),20,mint);
        void Link(string? path,bool learn=false){
            if(path==null)w.Links.Remove(f.Path);else w.Links[f.Path]=path;
            if(learn && path!=null)w.Aliases.Add(assets.First(x=>x.Path==path).Name.Title);
            Save(a);
        }
        Row(IconAction("sparkle",L("تلقائي","Automatic"),()=>Link(null)),
            IconAction("closed-captioning",L("مدمجة فقط","Embedded only"),()=>Link("")),
            IconAction("folder-open",L("اختيار ملف","Browse"),()=>{if(PickFile("Subtitles|*.srt;*.ass;*.ssa;*.vtt;*.sup;*.sub;*.idx") is {} file)Link(file);}));
        Say(L("الدرجات من 100. اختر ملفًا لهذه الحلقة أو احفظ اسمه البديل لبقية الحلقات.","Scores out of 100. Select a file once or learn its title for other episodes."));
        var searchWrap=new Grid{MaxWidth=360,HorizontalAlignment=HorizontalAlignment.Left,Margin=new(6,4,6,8)};
        var input=new TextBox{Padding=new(32,8,10,8),MinWidth=290,ToolTip=L("بحث في الترجمات","Search subtitles")};
        var searchIcon=new UTA.Ui.PhIcon{Kind="magnifying-glass",Size=15,Foreground=B(muted),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,Margin=new(10,0,10,0),IsHitTestVisible=false};
        var placeholder=new TextBlock{Text=L("بحث في الترجمات…","Search subtitles…"),Foreground=B(muted),Margin=new(34,0,12,0),VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
        searchWrap.Children.Add(input);
        searchWrap.Children.Add(searchIcon);
        searchWrap.Children.Add(placeholder);
        body.Children.Add(searchWrap);
        var list=new StackPanel();body.Children.Add(list);
        void Draw()
        {
            placeholder.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            list.Children.Clear();
            var candidates=input.Text.Length==0?matcher.Find(f,w):assets.Where(x=>x.Kind=="subs"&&x.Path.Contains(input.Text,StringComparison.OrdinalIgnoreCase)).Select(x=>new Link(x,0,""));
            foreach(var link in candidates.Take(60))
            {
                var x=link.Sub;
                var row=new DockPanel();
                var learn=Btn("+  "+L("تعلم","Learn"),()=>Link(x.Path,true));
                learn.ToolTip=x.Name.Title;
                learn.Margin=new(8,0,0,0);
                DockPanel.SetDock(learn,Dock.Right);
                row.Children.Add(learn);
                var detailsText=string.Join("   ·   ",new[]{link.Score>0?link.Score.ToString():"",link.Reason,x.Name.Lang,Path.GetFileName(x.Path)}.Where(s=>!string.IsNullOrWhiteSpace(s)));
                var btn=Btn(new TextBlock{Text=detailsText,TextTrimming=TextTrimming.CharacterEllipsis},()=>Link(x.Path));
                btn.HorizontalAlignment=HorizontalAlignment.Stretch;
                btn.HorizontalContentAlignment=HorizontalAlignment.Left;
                btn.ToolTip=x.Path;
                row.Children.Add(btn);
                list.Children.Add(MediaRow(row));
            }
        }
        input.TextChanged+=(_,_)=>Draw();Draw();
    }
    internal static bool TryParseSeconds(string input,out int seconds)
    {
        if(string.IsNullOrWhiteSpace(input)){seconds=0;return true;}
        if(!int.TryParse(input.Trim(),out int value)||value<0){seconds=0;return false;}
        seconds=Math.Clamp(value,0,3600);
        return true;
    }
    internal static bool TryParseOffsets(string input,out Dictionary<int,int> offsets)
    {
        offsets=[];
        foreach(var part in input.Split([',','،'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
        {
            var pair=part.Split('=');
            if(pair.Length!=2||!int.TryParse(pair[0].Trim(),out int season)||season<=0||!int.TryParse(pair[1].Trim(),out int offset)||offset<0)
                return false;
            offsets[season]=Math.Clamp(offset,0,99999);
        }
        return true;
    }
    internal void OpenEdit(Asset[] a)=>Edit(a);
    void Edit(Asset[] a)
    {
        body.Children.Clear();scroll.ScrollToTop();var w=For(a);
        body.MaxWidth=760;body.HorizontalAlignment=HorizontalAlignment.Left;
        Row(Btn("‹  "+TitleOf(a),Render));
        void Field(string name,string value,Func<string,bool> apply)
        {
            var card=new DockPanel();
            var editIcon=new UTA.Ui.PhIcon{Kind="pencil-simple",Size=16,Foreground=B(muted),VerticalAlignment=VerticalAlignment.Center,Margin=new(12,0,4,0)};
            DockPanel.SetDock(editIcon,Dock.Right);
            card.Children.Add(editIcon);
            var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            text.Children.Add(new TextBlock{Text=name,FontSize=12,Foreground=B(muted),Margin=new(0,0,0,2)});
            text.Children.Add(new TextBlock{Text=value==""?L("غير محدد","Not set"):value,FontSize=15,Foreground=B(value==""?muted:"#F2F7FF"),TextWrapping=TextWrapping.Wrap});
            card.Children.Add(text);
            var btn=Btn(card,()=>{if(Ask(name,value) is {} s && apply(s)){Save(a);Edit(a);}});
            btn.HorizontalAlignment=HorizontalAlignment.Stretch;
            btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            btn.Padding=new(16,11,16,11);
            btn.Margin=new(4,4,4,4);
            body.Children.Add(btn);
        }
        Say(L("معلومات العرض","Display info"),17,mint);
        Field(L("عنوان العرض","Display title"),w.Title,s=>{w.Title=s;return true;});
        Field(L("أسماء بديلة مفصولة بفاصلة","Aliases, comma separated"),string.Join(", ",w.Aliases),s=>{w.Aliases=s.Split([',','،'],StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).ToList();return true;});
        Say(L("اللغات والتوقيت","Languages & timing"),17,mint);
        Field(L("لغة الصوت","Audio languages")+"  (jpn,eng)",w.Audio,s=>{w.Audio=s;db.Remove<SeriesTrack>(a[0].Show+"|aid");return true;});
        Field(L("لغة الترجمة","Subtitle languages"),w.Sub,s=>{w.Sub=s;db.Remove<SeriesTrack>(a[0].Show+"|sid");return true;});
        Field(L("مدة المقدمة بالثواني","Intro seconds"),w.Intro.ToString(),s=>{
            if(!TryParseSeconds(s,out int seconds)){Notify(L("أدخل رقمًا صحيحًا بالثواني (0–3600)","Enter a whole number of seconds (0–3600)"),true);return false;}
            w.Intro=seconds;return true;
        });
        Field(L("مدة النهاية بالثواني","Ending seconds"),w.Ending.ToString(),s=>{
            if(!TryParseSeconds(s,out int seconds)){Notify(L("أدخل رقمًا صحيحًا بالثواني (0–3600)","Enter a whole number of seconds (0–3600)"),true);return false;}
            w.Ending=seconds;return true;
        });
        Field(L("إزاحة الترقيم المطلق لكل موسم","Absolute offsets by season")+"  (1=0,2=12)",string.Join(",",w.Offset.Select(k=>$"{k.Key}={k.Value}")),s=>{
            if(!TryParseOffsets(s,out var offsets)){Notify(L("استخدم الصيغة: 1=0,2=12","Use the format: 1=0,2=12"),true);return false;}
            w.Offset=offsets;return true;
        });
        Say(L("الغلاف والصورة","Poster & picture"),17,mint);
        Row(OutlinedAction("image",L("اختيار غلاف","Set poster"),()=>ChoosePoster(a)));
        Say(L("إعداد الصورة لهذا العمل","Picture preset for this title"),15,muted);
        var row=Row();
        foreach(var name in Picture.Presets.Prepend(""))row.Children.Add(Btn(name==""?L("من المشغل","From player"):name,()=>{w.Picture=name;w.PictureSettings=null;Save(a);},w.Picture==name));
    }
    static void Visit(string url)=>Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
}
