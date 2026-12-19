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

    void ChoosePoster(Asset[] title)
    {
        if(PickFile("Artwork|*.jpg;*.jpeg;*.png;*.webp;*.bmp") is not {} file)return;
        For(title).Poster=file;Save(title);
    }
    ContextMenu TitleMenu(Asset[] title,bool compact=false)
    {
        var menu=PopupMenu();
        void Add(string label,string icon,Action action)
        {
            var item=new MenuItem{Header=label,MinHeight=36,Icon=new PhIcon{Kind=icon,Size=18,Foreground=B(icon=="play"?mint:"#DCE6F0")}};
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
        menu.Items.Add(new Separator());
        if(title.Any(Metadata.Eligible))Add(L("تحديث المعلومات","Refresh metadata"),"arrows-clockwise",()=>RefreshMetadata([title[0].Show]));
        Add(L("تغيير البوستر","Change poster"),"image",()=>ChoosePoster(title));
        var change=new MenuItem{Header=L("تغيير نوع المحتوى","Change content type")};
        foreach(string kind in new[]{"auto","anime","movies","series","local"})
        {
            var choice=new MenuItem{Header=kind=="auto"?L("كشف تلقائي","Auto detect"):Label(kind)};
            choice.Click+=(_,_)=>SetType(title,kind);
            change.Items.Add(choice);
        }
        menu.Items.Add(change);
        Add(L("تصحيح المطابقة","Fix match"),"pencil-simple",()=>{ShowTitle(title[0].Show);Fix(title);});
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
