using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UTA.Player;

namespace UTA.Library;

internal sealed record WatchEvent(DateTime At,double Seconds,double Duration);
internal sealed record HistorySchema(bool Migrated);

internal sealed class ViewingHistory(Catalog db,string player)
{
    public void Migrate()
    {
        db.Batch(()=>{
            if(db.Get<HistorySchema>("v1")?.Migrated==true)return;
            foreach(var (path,view) in db.All<Viewed>())
                if(view.Last!=default&&(view.Seconds>0||view.Done))
                    db.Put(path,new WatchEvent(view.Last,view.Seconds,view.Duration));
            db.Put("v1",new HistorySchema(true));
        });
    }
    public void Log(string path,double time,double duration,bool complete)
    {
        var now=DateTime.UtcNow;
        db.Batch(()=>{
            bool watched=complete||db.Get<Viewed>(path)?.Done==true;
            db.Put(path,new Viewed(time,duration,watched,now));
            db.Put(path,new WatchEvent(now,time,duration));
        });
    }
    public void Delete(IEnumerable<string> files)=>db.Batch(()=>{
        foreach(string file in files)db.Remove<WatchEvent>(file);
    });
    public void Clear()=>db.Clear<WatchEvent>();
    public void Continue(string path,bool suppressed)
    {
        if(db.Get<Viewed>(path) is {} item)
            db.Put(path,item with{ContinueHidden=suppressed});
    }
    public void Mark(string path,bool done,double duration)
    {
        var old=db.Get<Viewed>(path)??new(0,duration,false,default);
        db.Put(path,old with{Done=done});
    }
    public void Reset(string path)
    {
        db.Remove<Viewed>(path);
        new ProgressStore(player).Clear(path);
    }
}

internal sealed partial class Hub
{
    readonly HashSet<string> selectedHistory=new(StringComparer.OrdinalIgnoreCase);
    Dictionary<string,WatchEvent> history=[];
    bool CanContinue(Asset a)=>View(a) is {ContinueHidden:false} v&&(v.Seconds>0||v.Done);
    DateTime LastContinue(Asset[] a)=>a.Where(x=>x.Name.Part!="Extra"&&CanContinue(x)).Select(x=>View(x)!.Last).DefaultIfEmpty().Max();

    internal bool ShowRecent(string path)=>db.Get<Viewed>(path) is not ({ContinueHidden:true} or {Done:true});
    internal void RecordViewing(string path,double time,double duration,bool complete)
    {
        if(!Path.IsPathFullyQualified(path))return;
        try{viewing.Log(path,time,duration,complete||duration>0&&time>=duration*db.Options.Threshold/100);}
        catch(Exception e){AppLog.Write(db.Folder,e.Message);}
    }

    bool selectingHistory;
    void ViewingPage(List<Asset[]> list)
    {
        var bind=list.SelectMany(a=>a.Select(f=>(f.Path,Group:a))).ToDictionary(x=>x.Path,x=>x.Group,StringComparer.OrdinalIgnoreCase);
        var entries=list.SelectMany(a=>a).Where(f=>history.ContainsKey(f.Path)).ToList();
        var indexed=assets.Select(a=>a.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string query=MediaName.Normalize(search.Text);
        foreach(string path in history.Keys.Where(p=>!indexed.Contains(p)))
        {
            string title=MediaName.Display(Path.GetFileNameWithoutExtension(path));
            if(query!=""&&!MediaName.Normalize(title).Contains(query))continue;
            var f=new Asset(path,"","local",0,0,default,MediaName.Parse(path,"local") with{Title=title},history[path].Duration)
                {Identity="history|"+path};
            bind[path]=[f];entries.Add(f);
        }
        entries=entries.OrderByDescending(f=>history[f.Path].At).ToList();
        var keys=entries.Select(f=>f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        selectedHistory.IntersectWith(keys);
        var remove=IconAction("trash",L("حذف المحدد","Delete selected"),()=>ChangeHistory(()=>viewing.Delete(selectedHistory.ToArray())));
        remove.IsEnabled=selectedHistory.Count>0;
        var picked=T("",13,muted);
        void Selection()
        {
            remove.IsEnabled=selectedHistory.Count>0;
            picked.Text=selectedHistory.Count==0?"":selectedHistory.Count+" "+L("محدد","selected");
        }
        Selection();
        var clear=IconAction("trash",L("مسح السجل","Clear history"),()=>{
            if(Confirm(L("مسح سجل المشاهدة بالكامل مع الاحتفاظ بمواضع التوقف؟","Clear all watch history and keep resume positions?")))
                ChangeHistory(viewing.Clear);
        });
        clear.Foreground=B("#F3A7AD");clear.BorderBrush=B("#46515F");clear.BorderThickness=new(1);clear.Background=Brushes.Transparent;
        if(clear.Content is StackPanel clearContent && clearContent.Children[0] is UTA.Ui.PhIcon clearIcon)clearIcon.Foreground=B("#F3A7AD");
        var tools=new WrapPanel();
        tools.Children.Add(IconAction(selectingHistory?"check":"check-square",selectingHistory?L("تم","Done"):L("تحديد","Select"),()=>{
            selectingHistory=!selectingHistory;selectedHistory.Clear();Render();
        }));
        if(selectingHistory)
        {
            tools.Children.Add(Btn(L("تحديد المعروض","Select visible"),()=>{
                selectedHistory.UnionWith(entries.Take(limit).Select(f=>f.Path));Render();
            }));
            tools.Children.Add(remove);tools.Children.Add(picked);
        }
        section.Text=Label("history")+"  ·  "+entries.Count;
        if(history.Count>0){tools.Children.Add(clear);actions.Children.Add(tools);}
        if(entries.Count==0){Say(L("لا يوجد سجل مشاهدة","No viewing history"),16);return;}
        var today=DateTime.Today;
        var monday=today.AddDays(-((int)today.DayOfWeek+6)%7);
        string DateGroup(DateTime utc)
        {
            var date=utc.ToLocalTime().Date;
            return date==today?L("اليوم","Today"):date==today.AddDays(-1)?L("أمس","Yesterday"):
                date>=monday?L("هذا الأسبوع","This week"):L("سابقًا","Earlier");
        }
        foreach(var day in entries.Take(limit).GroupBy(f=>DateGroup(history[f.Path].At)))
        {
            var date=T(day.Key,16,muted,true);date.Margin=new(8,19,8,2);body.Children.Add(date);
            foreach(var f in day)
            {
                var show=bind[f.Path];
                var item=history[f.Path];
                var line=new Grid();
                foreach(var width in new[]{GridLength.Auto,GridLength.Auto,new GridLength(1,GridUnitType.Star),GridLength.Auto,GridLength.Auto})
                    line.ColumnDefinitions.Add(new ColumnDefinition{Width=width});
                void Add(UIElement c,int column){Grid.SetColumn(c,column);line.Children.Add(c);}
                var check=new CheckBox{IsChecked=selectedHistory.Contains(f.Path),VerticalAlignment=VerticalAlignment.Center,Margin=new(5,0,12,0)};
                check.ToolTip=L("تحديد","Select");
                check.Click+=(_,_)=>{if(check.IsChecked==true)selectedHistory.Add(f.Path);else selectedHistory.Remove(f.Path);Selection();};
                if(selectingHistory)Add(check,0);
                var image=new Border{Width=76,Height=114,CornerRadius=new(9),Background=B(panel),Margin=new(2,0,12,0)};
                LoadCover(image,show,fallback:f);
                Add(image,1);
                var p=new StackPanel{VerticalAlignment=VerticalAlignment.Center,MaxWidth=540,HorizontalAlignment=HorizontalAlignment.Left};
                var fraction=item.Duration>0?Math.Clamp(item.Seconds/item.Duration,0,1):0;
                var heading=T(TitleOf(show),18,"#F3F6FA",true);heading.TextTrimming=TextTrimming.CharacterEllipsis;heading.MaxHeight=48;
                p.Children.Add(heading);
                string slot=f.Name.Episode>0?EpisodeLabel(f):Label(f.Kind);
                p.Children.Add(T(slot+"    ·    "+item.At.ToLocalTime().ToString("g"),14,muted));
                var facts=string.Join("   ·   ",new[]{f.Quality,item.Duration>0?fraction.ToString("P0"):""}.Where(t=>t!=""&&t!="—"));
                if(facts!="")p.Children.Add(T(facts,13,mint));
                if(item.Duration>0)
                {
                    var progress=WatchLine("history",f.Path,fraction);
                    p.Children.Add(progress);
                    line.SizeChanged+=(_,_)=>p.Width=Math.Clamp(line.ActualWidth-230,80,480);
                }
                Add(p,2);
                var resume=PlayRing(()=>{
                    if(shows.ContainsKey(f.Show))Play(show,f);
                    else if(File.Exists(f.Path))Owner.Play(new([f.Path]));
                });
                resume.ToolTip=L("متابعة","Resume");
                resume.IsEnabled=File.Exists(f.Path);
                resume.VerticalAlignment=VerticalAlignment.Center;Add(resume,3);
                var menu=Btn("⋯",()=>{});menu.ToolTip=L("خيارات السجل","History options");
                menu.VerticalAlignment=VerticalAlignment.Center;menu.FontSize=21;menu.Padding=new(9);menu.Background=Brushes.Transparent;
                var popup=PopupMenu();popup.PlacementTarget=menu;
                menu.Click+=(_,_)=>popup.IsOpen=true;
                void Item(string title,string icon,Action apply)
                {
                    var m=new MenuItem{Header=title,Icon=new Ui.PhIcon{Kind=icon,Size=17}};m.Click+=(_,_)=>apply();popup.Items.Add(m);
                }
                if(shows.ContainsKey(f.Show))Item(L("صفحة العمل","Title details"),"info",()=>ShowTitle(f.Show));
                Item(L("حذف العنصر","Delete entry"),"trash",()=>ChangeHistory(()=>viewing.Delete([f.Path])));
                Item(L("حذف سجل الحلقة","Delete episode history"),"trash",()=>ChangeHistory(()=>viewing.Delete(show.Where(x=>x.Name.Slot==f.Name.Slot).Select(x=>x.Path))));
                Item(L("حذف سجل العمل","Delete title history"),"trash",()=>ChangeHistory(()=>viewing.Delete(show.Select(x=>x.Path))));
                ViewingActions(Item,f,show);
                Add(menu,4);
                body.Children.Add(MediaRow(line));
            }
        }
        if(entries.Count>limit)More();
    }

    void ViewingActions(Action<string,string,Action> add,Asset f,Asset[] show)
    {
        add(L("إزالة من المتابعة","Remove from Continue Watching"),"minus",()=>ChangeHistory(()=>{foreach(var file in show)viewing.Continue(file.Path,true);}));
        add(L("تصفير التقدم","Reset watch progress"),"arrow-counter-clockwise",()=>{
            if(Confirm(L("تصفير موضع التوقف لهذا الإصدار؟","Reset this version’s resume position?")))
                ChangeHistory(()=>viewing.Reset(f.Path));
        });
        add(L("تمت المشاهدة","Mark as watched"),"check",()=>ChangeHistory(()=>viewing.Mark(f.Path,true,f.Seconds)));
        add(L("لم تتم المشاهدة","Mark as unwatched"),"circle",()=>ChangeHistory(()=>viewing.Mark(f.Path,false,f.Seconds)));
    }
    void ChangeHistory(Action change)
    {
        var top=scroll.VerticalOffset;
        change();
        Reload();RestoreScroll(top);
    }
}
