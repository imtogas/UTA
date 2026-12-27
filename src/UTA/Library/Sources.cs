using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;
using System.Text.RegularExpressions;
namespace UTA.Library;

internal sealed partial class Hub
{
    string TypeLabel(string kind)=>kind=="auto"?L("الكشف التلقائي","Auto detect"):Label(kind);
    void FolderMenu(string? direct=null)
    {
        if(direct is "movies" or "series" or "anime" or "local" or "subs"){Pick(direct);return;}
        var menu=PopupMenu();
        foreach(string k in new[]{"auto","anime","movies","series","local","subs"})
        {
            var item=new MenuItem{Header=TypeLabel(k)+(k=="auto"?L("   ·   موصى به","   ·   Recommended"):"")};
            item.Click+=(_,_)=>Pick(k);
            menu.Items.Add(item);
        }
        menu.IsOpen=true;
        void Pick(string kind)
        {
            if(PickFolder() is {} path)AddRoot(path,kind);
        }
    }

    void AddRoot(string path,string kind)
    {
        var o=db.Options;
        if(o.Roots.Any(r=>r.Path.Equals(path,StringComparison.OrdinalIgnoreCase)))
        {Notify(L("المجلد مضاف مسبقًا","Folder already added"),true);return;}
        string label=Path.GetFileName(path);
        o.Roots.Add(new(path,kind,label==""?path:label));
        db.Put("main",o);index.Watch();index.Rescan(path);index.Fetch();Reload();Notify(L("أُضيف المجلد وبدأت الفهرسة","Folder added to the indexing queue"));
    }

    void Sources()
    {
        var o=db.Options;
        void Change(bool watch=false){db.Put("main",o);if(watch)index.Watch(true);Reload();}
        int start=body.Children.Count;
        Row(T(L("مجلداتك","Your folders"),18,"#F2F3F5",true),OutlinedAction("plus",L("إضافة مجلد","Add folder"),()=>FolderMenu()));
        GroupOptions(start);
        foreach(var r in o.Roots.Where(r=>r.Kind!="subs"))Folder(r);
        var subRoots=o.Roots.Where(r=>r.Kind=="subs").ToArray();
        if(subRoots.Length>0)
        {
            Say(L("مجلدات الترجمة","Subtitle folders"),18,"#F2F3F5");
            foreach(var r in subRoots)Folder(r);
        }
        void Folder(Root r)
        {
            var row=new DockPanel();
            var menu=PopupMenu();
            void Option(string label,string icon,Action run)
            {
                var item=new MenuItem{Header=label,Icon=new Ui.PhIcon{Kind=icon,Size=17}};
                item.Click+=(_,_)=>{try{run();}catch(Exception ex){Notify(ex.Message,true);}};
                menu.Items.Add(item);
            }
            if(r.Kind!="subs")
            {
                var type=new MenuItem{Header=L("تغيير نوع المحتوى","Change content type")};
                foreach(var k in new[]{"auto","anime","movies","series","local"})
                {
                    var item=new MenuItem{Header=TypeLabel(k),IsChecked=r.Kind==k};
                    item.Click+=(_,_)=>{o.Roots[o.Roots.IndexOf(r)]=r with{Kind=k};Change();index.Fetch();};
                    type.Items.Add(item);
                }
                menu.Items.Add(type);
            }
            Option(L("تعديل الاسم","Edit label"),"pencil-simple",()=>{if(Ask(Label(r.Kind),r.Label) is {Length:>0} title){o.Roots[o.Roots.IndexOf(r)]=r with{Label=title};Change();}});
            Option(L("إعادة الفحص","Rescan folder"),"arrow-clockwise",()=>{index.Rescan(r.Path);Render();});
            Option(L("فتح الموقع","Open folder location"),"folder-open",()=>{if(Directory.Exists(r.Path))System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(r.Path){UseShellExecute=true});});
            Option(L("إزالة من المكتبة","Remove from library"),"trash",()=>{
                if(!Confirm(L("إزالة المجلد من مكتبة UTA فقط؟ ستبقى ملفاتك على الجهاز.","Remove this folder from UTA only? Files on disk will stay in place.")))return;
                o.Roots.Remove(r);Change(true);
            });
            var more=Btn("⋯",()=>{menu.PlacementTarget=row;menu.IsOpen=true;});
            more.Background=Brushes.Transparent;more.FontSize=18;more.ToolTip=L("خيارات المجلد","Folder options");
            DockPanel.SetDock(more,Dock.Right);row.Children.Add(more);row.ContextMenu=menu;
            row.Children.Add(new Ui.PhIcon{Kind="folder",Size=23,Foreground=B(muted),Margin=new(8)});
            var info=new StackPanel();
            info.Children.Add(T(r.Label,16,"#F2F3F5",true));
            var path=T(r.Path+(r.Pair!=""?"   ↔  "+r.Pair:""),13,muted);
            path.FlowDirection=FlowDirection.LeftToRight;info.Children.Add(path);
            int count=r.Kind=="subs"?assets.Count(a=>a.Root==r.Path):shows.Values.Count(a=>a.Any(f=>f.Root==r.Path));
            string state=o.Pause?L("متوقف","Paused"):index.Pending(r.Path)?L("جارٍ الفهرسة","Indexing…"):!Directory.Exists(r.Path)?L("غير متصل","Offline"):L("مفهرس","Indexed");
            info.Children.Add(T($"{TypeLabel(r.Kind)}   ·   {state}   ·   {count}",13,mint));
            row.Children.Add(info);body.Children.Add(Tile(row));
        }
        start=body.Children.Count;
        Say(L("الفهرسة","Indexing"),18,"#F2F3F5");
        if(index.Error!="")Say(index.Error);
        Toggle(L("متابعة تغييرات المجلدات تلقائيًا","Automatic scanning"),o.Automatic,b=>{o.Automatic=b;db.Put("main",o);index.Watch();});
        SettingsGroup(L("خيارات الفهرسة المتقدمة","Advanced indexing"),o.Pause||index.Error!="",p=>{
            var pairBtn=Btn(L("ربط مجلد عمل واحد بمجلد ترجماته","Pair one show's folder with its subtitles"),()=>{
                if(PickFolder() is not {} video || PickFolder() is not {} subs || video.Equals(subs,StringComparison.OrdinalIgnoreCase))return;
                if(!Confirm(video+"\n↔\n"+subs+"\n"+L("هل المجلدان للعمل نفسه؟","Both folders for the same title?")))return;
                var existing=o.Roots.FirstOrDefault(x=>x.Path==video);
                if(existing?.Kind=="subs" || o.Roots.Any(x=>x.Path==subs&&x.Kind!="subs"))return;
                if(existing==null)o.Roots.Add(new(video,"anime",Path.GetFileName(video)));
                o.Roots.RemoveAll(x=>x.Path==subs);o.Roots.Add(new(subs,"subs",Path.GetFileName(subs),video));Change(true);
            });
            pairBtn.HorizontalAlignment=HorizontalAlignment.Left;
            pairBtn.Margin=new(6,4,6,4);
            p.Children.Add(pairBtn);
            Toggle(L("تعليق الفهرسة","Pause indexing"),o.Pause,value=>{o.Pause=value;db.Put("main",o);},p);
            if(db.All<Revision>().Any(x=>x.Value.Hidden))
            {
                var restoreBtn=Btn(L("إظهار الأعمال المخفية","Restore hidden titles"),()=>{foreach(var x in db.All<Revision>().Where(x=>x.Value.Hidden))db.Put(x.Key,x.Value with{Hidden=false});Reload();});
                restoreBtn.HorizontalAlignment=HorizontalAlignment.Left;
                restoreBtn.Margin=new(6,4,6,4);
                p.Children.Add(restoreBtn);
            }
            p.Children.Add(T(L("يمكن تعليق الفحص أثناء اللعب من الإعدادات العامة.","See General to pause scanning while gaming."),13,muted));
        });
        GroupOptions(start);
    }
    void Credits()
    {
        Row(Btn("TVmaze · CC BY-SA ↗",()=>Visit("https://www.tvmaze.com/api")),Btn("Kitsu ↗",()=>Visit("https://kitsu.app/")));
        var stream=Application.GetResourceStream(new Uri("/UTA;component/Assets/tmdb-credit.svg",UriKind.Relative)).Stream;
        using(stream)
        {
            var path=XDocument.Load(stream).Descendants().First(x=>x.Name.LocalName=="path").Attribute("d")!.Value;
            path=Regex.Replace(path,@"([aA][-.\d]+ [-.\d]+ 0 )([01])([01])","$1$2 $3 ");
            var fill=new LinearGradientBrush();fill.GradientStops.Add(new(B("#90CEA1").Color,0));fill.GradientStops.Add(new(B("#3CBEC9").Color,.56));fill.GradientStops.Add(new(B("#00B3E5").Color,1));
            Row(new System.Windows.Shapes.Path{Data=Geometry.Parse(path),Fill=fill,Stretch=Stretch.Uniform,Width=115,Margin=new(9),FlowDirection=FlowDirection.LeftToRight});
        }
        Say("This product uses the TMDB API but is not endorsed or certified by TMDB.",12);
    }
}
