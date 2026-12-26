using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace UTA.Library;
internal sealed partial class Hub
{
    internal StackPanel FixBody => body;
    void Correct(Asset[] files,Func<Revision,Revision> change,string next)
    {
        foreach(var f in files)db.Put(f.Path,change(db.Get<Revision>(f.Path)??new()));
        detail=next;selected=null;Reload();
    }
    void MergeInto(Asset[] source,Asset[] target)
    {
        var w=For(target);
        var old=For(source);
        Recognition.Merge(w,old);
        w.Aliases=w.Aliases.Append(source[0].Name.Title).Distinct().ToList();
        db.Put(target[0].Show,w);
        Correct(source,r=>r with{Target=target[0].Show,Kind=target[0].Kind},target[0].Show);
    }
    void SetType(Asset[] files,string kind)
    {
        db.Batch(()=>{
            foreach(var f in files)
            {
                var rev=db.Get<Revision>(f.Path)??new();
                db.Put(f.Path,rev with{Kind=kind=="auto"?null:kind});
            }
        });
        Reload();
    }
    internal void Fix(Asset[] a)
    {
        body.Children.Clear();scroll.ScrollToTop();
        Row(Btn("‹  "+TitleOf(a),Render));
        Say(L("مطابقة المعلومات","Match metadata"),17,mint);
        var searchMeta=OutlinedAction("magnifying-glass",L("بحث عن معلومات","Search Metadata"),()=>Candidates(a),L("فتح نافذة البحث عن معلومات العمل","Open manual metadata search"));
        Row(searchMeta,
            IconAction("arrows-clockwise",L("تحديث المعلومات","Refresh metadata"),()=>RefreshMetadata([a[0].Show])),
            IconAction("pencil-simple",L("تعديل الاسم والغلاف","Title & poster"),()=>Edit(a)));
        Say(L("تغيير التصنيف","Change media type"),17,mint);
        var types=Row();
        foreach(var k in new[]{"auto","anime","movies","series","local","unmatched"})
            types.Children.Add(Btn(Label(k),()=>SetType(a,k),a[0].Kind==k));
        Say(L("دمج مع عمل آخر","Merge into another title"),17,mint);
        var merge=new ComboBox{Width=300,Margin=new(6)};
        foreach(var t in shows.Values.Where(t=>t[0].Show!=a[0].Show).OrderBy(TitleOf))
            merge.Items.Add(new ComboBoxItem{Content=TitleOf(t)+"   "+(t[0].Name.Year>0?t[0].Name.Year:""),Tag=t});
        Row(merge,Btn(L("دمج","Merge"),()=>{
            if(merge.SelectedItem is ComboBoxItem{Tag:Asset[] t} && Confirm(TitleOf(a)+"  →  "+TitleOf(t)+" ?"))MergeInto(a,t);
        }));
        Say(L("إدارة العمل","Title actions"),17,mint);
        var removeTitle=IconAction("eye-slash",L("إزالة من المكتبة","Remove from library"),()=>{
            if(Confirm(L("إخفاء العمل دون حذف ملفاته؟","Hide this title and keep its files?")))Correct(a,r=>r with{Hidden=true},"");
        });
        removeTitle.Foreground=B("#F3A7AD");
        removeTitle.BorderBrush=B("#46515F");
        removeTitle.BorderThickness=new(1);
        removeTitle.Background=Brushes.Transparent;
        Row(IconAction("arrows-clockwise",L("إعادة فحص المجلد","Rescan folder"),()=>{foreach(var root in a.Select(x=>x.Root).Distinct(StringComparer.OrdinalIgnoreCase))index.Rescan(root);status.Text=L("في الانتظار","Queued");}),
            removeTitle);
        Say(L("تعديل ملفات العمل","Correct individual files"),17,mint);
        foreach(var f in a){
            void Set(bool season)
            {
                if(int.TryParse(Ask(season?L("رقم الموسم","Season"):L("رقم الحلقة","Episode"),(season?f.Name.Season:f.Name.Episode).ToString()),out int n)&& n>=(season?-1:0)&&n<=99999)
                    Correct([f],r=>season?r with{Season=n}:r with{Episode=n,Part=""},f.Show);
            }
            Button Small(string label,Action run)
            {
                var b=Btn(label,run);
                b.Padding=new(10,6,10,6);
                b.Margin=new(3,2,3,2);
                b.FontSize=13;
                return b;
            }
            var fileActions=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};
            fileActions.Children.Add(Small(L("الموسم","Season"),()=>Set(true)));
            fileActions.Children.Add(Small(L("الحلقة","Episode"),()=>Set(false)));
            fileActions.Children.Add(Small(f.Name.Part=="Extra"?L("استعادة","Restore"):Label("extras"),()=>Correct([f],r=>r with{Part=f.Name.Part=="Extra"?"":"Extra"},f.Show)));
            fileActions.Children.Add(Small(L("فصل","Split"),()=>{
                if(Ask(L("عنوان مستقل","New title"),f.Name.Title) is not {Length:>0} title)return;
                var key="manual|"+Guid.NewGuid().ToString("N");
                var settings=db.For(f.Show);settings.Title=title;settings.Data=null;settings.Pinned=null;settings.Checked=default;settings.Poster="";
                db.Put(key,settings);
                Correct([f],r=>r with{Target=key,Title=title},key);
            }));
            var line=new DockPanel();
            DockPanel.SetDock(fileActions,Dock.Right);
            line.Children.Add(fileActions);
            var fileName=new TextBlock{
                Text=Path.GetFileName(f.Path),
                FontSize=14,
                Foreground=B("#E4E9F1"),
                FlowDirection=FlowDirection.LeftToRight,
                TextTrimming=TextTrimming.CharacterEllipsis,
                VerticalAlignment=VerticalAlignment.Center,
                Margin=new(4,2,12,2),
                ToolTip=f.Path
            };
            line.Children.Add(fileName);
            body.Children.Add(MediaRow(line));
        }
    }
}
