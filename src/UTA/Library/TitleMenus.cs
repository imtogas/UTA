using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UTA.Ui;

namespace UTA.Library;
internal sealed partial class Hub
{
    internal static Asset? ResumeTarget(Asset[] title,Func<Asset,Viewed?> view)
    {
        var slots=title.Where(x=>x.Name.Part!="Extra").GroupBy(x=>x.Name.Slot).ToArray();
        var last=slots.SelectMany(g=>g).Where(x=>view(x) is {ContinueHidden:false,Seconds:>0})
            .MaxBy(x=>view(x)!.Last);
        if(last==null)return null;
        var remaining=slots.Where(g=>!g.Any(x=>view(x)?.Done==true)).ToArray();
        var partial=remaining.SelectMany(g=>g).Where(x=>view(x) is {ContinueHidden:false,Seconds:>0})
            .MaxBy(x=>view(x)!.Last);
        if(partial!=null)return partial;
        // Only offer a later episode, never a completed alternate encode or a bonus clip.
        return slots.SkipWhile(g=>g.Key!=last.Name.Slot).Skip(1)
            .Where(g=>!g.Any(x=>view(x)?.Done==true))
            .SelectMany(g=>g).FirstOrDefault(x=>x.Name.Part==last.Name.Part && view(x)?.ContinueHidden!=true);
    }
    bool InContinue(Asset[] title)=>ResumeTarget(title,View)!=null;

    void RemoveTitleFromContinue(Asset[] title)=>ChangeHistory(()=>
        db.Batch(()=>{foreach(var file in title)viewing.Continue(file.Path,true);}));

    void RelatedTitles(Asset[] title,Work w)
    {
        var collection=w.Data?.CollectionId;
        bool movies=!string.IsNullOrEmpty(collection);
        if(!movies && (w.Pinned==null || title[0].Kind is not ("series" or "anime")))return;
        var related=shows.Values.Where(other=>{
            if(other[0].Show==title[0].Show)return false;
            var item=For(other);
            return movies?item.Data?.CollectionId==collection:
                item.Pinned?.Provider==w.Pinned!.Provider && item.Pinned?.Id==w.Pinned.Id;
        }).OrderBy(YearOf).ThenBy(TitleOf).ToArray();
        if(related.Length==0)return;
        Say(movies && w.Data!.CollectionName!=""?w.Data.CollectionName:L("في المجموعة نفسها","In this collection"),17,"#F2F5F8");
        Cards(related,true);
    }

    void ChoosePoster(Asset[] title)
    {
        var w=For(title);
        var options=(w.Data?.Posters??[]).Prepend(w.Data?.Poster??"").Where(url=>url!="").Distinct().Take(8).ToArray();
        void PickLocal()
        {
            if(PickFile("Artwork|*.jpg;*.jpeg;*.png;*.webp;*.bmp") is not {} file)return;
            w.Poster=file;w.PosterUrl="";Save(title);
        }
        if(options.Length==0 && w.Poster=="" && w.PosterUrl==""){PickLocal();return;}
        var menu=PopupMenu();
        var local=new MenuItem{Icon=new PhIcon{Kind="folder-open",Size=17},Header=L("اختيار صورة من الجهاز","Choose a local image")};
        local.Click+=(_,_)=>PickLocal();menu.Items.Add(local);
        var reset=new MenuItem{Icon=new PhIcon{Kind="arrow-counter-clockwise",Size=17},Header=L("الغلاف الافتراضي","Default poster")};
        reset.Click+=(_,_)=>{w.Poster=w.PosterUrl="";Save(title);};
        menu.Items.Add(reset);
        if(options.Length>0)
        {
            var tiles=new WrapPanel{Width=Math.Min(4,options.Length)*108};
            foreach(string url in options)
            {
                var poster=new Border{Width=92,Height=138,Background=B(panel),CornerRadius=new(7)};
                var pick=Btn(poster,()=>{
                    if(poster.Background is not ImageBrush){Notify(L("الصورة غير متاحة","Image unavailable"),true);return;}
                    menu.IsOpen=false;
                    w.Poster="";w.PosterUrl=url;Save(title);
                },w.PosterUrl==url);
                pick.Padding=new(3);pick.Margin=new(4);pick.ToolTip=L("اختيار الغلاف","Use this poster");
                tiles.Children.Add(pick);
                Still(poster,url);
            }
            menu.Items.Add(new MenuItem{Header=tiles,StaysOpenOnClick=true,Focusable=false});
        }
        menu.IsOpen=true;
    }
    ContextMenu TitleMenu(Asset[] title,bool compact=false)
    {
        var menu=PopupMenu();
        void Add(string label,string icon,Action action)
        {
            var item=new MenuItem{Header=label,MinHeight=36,Icon=new PhIcon{Kind=icon,Size=18,Mirrors=icon is "arrow-left" or "arrow-right",Foreground=B(icon=="play"?mint:"#DCE6F0")}};
            item.Click+=(_,_)=>{try{action();}catch(Exception ex){Notify(ex.Message,true);}};
            menu.Items.Add(item);
        }
        var regular=title.Where(x=>x.Name.Part!="Extra").ToArray();
        var files=regular.Length>0?regular:title;
        var available=files.FirstOrDefault(x=>File.Exists(x.Path));
        if(compact)
        {
            Add(L("أكمل المشاهدة","Continue watching"),"play",()=>Play(title,ResumeTarget(title,View),true));
            Add(L("عرض التفاصيل","View details"),"info",()=>ShowTitle(title[0].Show));
            Add(L("إزالة من أكمل المشاهدة","Remove from Continue Watching"),"eye-slash",()=>RemoveTitleFromContinue(title));
            menu.Items.Add(new Separator());
            Reset();
            return menu;
        }
        if(available!=null)
        {
            Add(L("تشغيل","Play"),"play",()=>Play(title,available));
            if(files.Any(Started))Add(L("أكمل المشاهدة","Continue watching"),"clock-counter-clockwise",()=>Play(title,null,true));
        }
        Add(L("عرض التفاصيل","View details"),"rows",()=>ShowTitle(title[0].Show));
        Add(For(title).Favorite?L("إزالة من المفضلة","Remove from favorites"):L("إضافة إلى المفضلة","Add to favorites"),
            "star",()=>{var favorite=For(title).Favorite=!For(title).Favorite;Save(title);
                Notify(favorite?L("أُضيف إلى المفضلة","Added to favorites"):L("أُزيل من المفضلة","Removed from favorites"));});
        Add(For(title).Later?L("إزالة من المشاهدة لاحقًا","Remove from Watch later"):L("المشاهدة لاحقًا","Watch later"),
            "clock-counter-clockwise",()=>{var w=For(title);w.Later=!w.Later;Save(title);
                Notify(w.Later?L("أُضيف إلى المشاهدة لاحقًا","Added to Watch later"):L("أُزيل من المشاهدة لاحقًا","Removed from Watch later"));});
        menu.Items.Add(new Separator());
        if(title.Any(Metadata.Eligible))Add(L("تحديث المعلومات","Refresh metadata"),"arrows-clockwise",()=>RefreshMetadata([title[0].Show]));
        Add(L("تغيير البوستر","Change poster"),"image",()=>ChoosePoster(title));
        var change=new MenuItem{Icon=new PhIcon{Kind="stack",Size=17},Header=L("تغيير نوع المحتوى","Change content type")};
        foreach(string kind in new[]{"auto","anime","movies","series","local"})
        {
            var choice=new MenuItem{Header=kind=="auto"?L("كشف تلقائي","Auto detect"):Label(kind)};
            choice.Click+=(_,_)=>SetType(title,kind);
            change.Items.Add(choice);
        }
        menu.Items.Add(change);
        Add(L("تصحيح المطابقة","Fix match"),"pencil-simple",()=>{ShowTitle(title[0].Show);Fix(title);});
        if(title.Any(EpisodeRename.Regular))
            Add(L("إعادة تسمية الحلقات","Rename Episodes"),"pencil-simple",()=>RenameEpisodes(title));
        if(available!=null)Add(L("فتح موقع الملف","Open file location"),"folder-open",()=>{
            Process.Start(new ProcessStartInfo("explorer.exe","/select,\""+available.Path+"\""){UseShellExecute=true});
        });
        if(files.Any(Started))menu.Items.Add(new Separator());
        if(InContinue(title))Add(L("إزالة من أكمل المشاهدة","Remove from Continue Watching"),"minus",()=>RemoveTitleFromContinue(title));
        if(files.Any(Started))Reset();
        void Reset()=>Add(L("تصفير تقدم المشاهدة","Reset watch progress"),"arrow-counter-clockwise",()=>{
            if(Confirm(L("تصفير تقدم هذا العمل مع إبقاء سجل المشاهدة؟","Reset this title’s progress and keep its history?")))
                ChangeHistory(()=>{foreach(var file in files)viewing.Reset(file.Path);});
        });
        if(files.Any(f=>!Done(f)))Add(L("تمت المشاهدة","Mark as watched"),"check",()=>Mark(files,true));
        if(files.Any(Done))Add(L("لم تتم المشاهدة","Mark as unwatched"),"arrow-left",()=>Mark(files,false));
        return menu;
    }

    Button AttachTitleMenu(FrameworkElement target,Asset[] title,bool compact=false)
    {
        // Build only for the card being opened. Avoid disk probes and menu trees per poster.
        Button more=null!;
        more=Btn("⋯",()=>OpenPopup(TitleMenu(title,compact),more));
        more.Background=B("#DC202B38");more.FontSize=17;
        more.ToolTip=L("خيارات العمل","Title options");
        target.ContextMenuOpening+=(_,e)=>{
            e.Handled=true;
            var menu=TitleMenu(title);
            if(e.CursorLeft<0)OpenPopup(menu,more);
            else {menu.PlacementTarget=target;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.MousePoint;menu.IsOpen=true;}
        };
        System.Windows.Automation.AutomationProperties.SetName(more,more.ToolTip.ToString());
        return more;
    }
}
