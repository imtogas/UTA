using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UTA.Ui;
namespace UTA.Library;

internal sealed partial class Hub
{
    readonly TextBlock section=T("",21,"#F2F3F5",true);
    readonly WrapPanel actions=new();
    string order="",resolution="",year="",state="";
    bool filtered=>genre!=""||rootFilter!=""||year!=""||resolution!=""||state!="";
    void ClearFilters()
    {
        genre=rootFilter=year=resolution=state="";
        search.Clear();filter.Stop();limit=40;
    }
    void Toolbar(List<Asset[]> list,string[] genres)
    {
        section.Text=Label(page)+"  ·  "+list.Count;
        actions.Children.Clear();
        if(page=="history")return;
        void Apply(Action change){change();limit=40;scroll.ScrollToTop();Render();}
        MenuItem ActionItem(string text,Action action,bool selected=false,string? icon=null)
        {
            var option=new MenuItem{Header=text,IsChecked=selected};
            if(icon!=null)option.Icon=new PhIcon{Kind=icon,Size=17};
            option.Click+=(_,_)=>Apply(action);
            return option;
        }
        void Filter()
        {
            var popup=PopupMenu();
            void Choices(string title,IEnumerable<string> choices,string active,Action<string> set)
            {
                var parent=new MenuItem{Header=title,Icon=new PhIcon{Kind="rows",Size=17}};
                foreach(string item in choices.Where(v=>v.Length>0).Distinct().Order())
                    parent.Items.Add(ActionItem(item,()=>set(item),active==item));
                if(parent.Items.Count>0)popup.Items.Add(parent);
            }
            Choices(L("التصنيف","Genre"),genres,genre,v=>genre=v);
            Choices(L("السنة","Year"),shows.Values.Select(YearOf),year,v=>year=v);
            Choices(L("الدقة","Resolution"),assets.Where(x=>x.Kind!="subs"&&x.Quality!="—").Select(x=>x.Quality),resolution,v=>resolution=v);
            foreach(string key in new[]{"watched","unwatched","arabic","favorites"})
                popup.Items.Add(ActionItem(Label(key),()=>state=state==key?"":key,state==key,key switch{"watched"=>"check-square","unwatched"=>"circle","arabic"=>"closed-captioning",_=>"star"}));
            popup.Items.Add(new Separator());
            foreach(var tab in new[]{"all","continue","later","new","local","extras","unmatched"})
                popup.Items.Add(ActionItem(Label(tab),()=>Go(tab),icon:tab switch{"continue"=>"play","later"=>"clock-counter-clockwise","local"=>"file-video","new"=>"sparkle","unmatched"=>"magnifying-glass",_=>"stack"}));
            foreach(var r in db.Options.Roots.Where(r=>r.Kind!="subs"))
                popup.Items.Add(ActionItem(r.Label,()=>Go("all",r.Path),icon:"folder"));
            popup.IsOpen=true;
        }
        static StackPanel DropLabel(string text)
        {
            var stack=new StackPanel{Orientation=Orientation.Horizontal};
            stack.Children.Add(new TextBlock{Text=text,VerticalAlignment=VerticalAlignment.Center});
            stack.Children.Add(new PhIcon{Kind="caret-down",Size=14,Margin=new(6,1,0,0),VerticalAlignment=VerticalAlignment.Center});
            return stack;
        }
        actions.Children.Add(Btn(DropLabel(L("تصفية","Filter")),Filter,filtered));
        actions.Children.Add(Btn(order==""?DropLabel(L("ترتيب","Sort")):(object)Label(order),()=>{
            var sort=PopupMenu();
            foreach(var k in new[]{"","title","new","year","history"})
                sort.Items.Add(ActionItem(k==""?L("افتراضي","Default"):Label(k),()=>order=k,k==order));
            sort.IsOpen=true;
        }));
        if(page!="favorites" && (list.Count>0 || filtered || search.Text!=""))actions.Children.Add(OutlinedAction("plus",L("إضافة مجلد","Add folder"),()=>FolderMenu(page)));
        if(filtered||search.Text!="")
            Row(Btn("×   "+L("مسح الفلاتر","Clear filters"),ClearAndRender),
                T(string.Join("    ·    ",new[]{genre,year,resolution,Label(state),rootFilter}.Where(x=>x!="")),14,mint));
        void ClearAndRender()=>Apply(ClearFilters);
    }
    string YearOf(Asset[] a)=>For(a).Data?.Year is {Length:>0} y?y:a[0].Name.Year>0?a[0].Name.Year.ToString():"";
    bool Matches(Asset[] a)=>(year==""||YearOf(a)==year) && (resolution==""||a.Any(x=>x.Quality==resolution))
        && (state switch{
            "watched"=>a.Where(x=>x.Name.Part!="Extra").All(Done),
            "unwatched"=>a.Any(x=>x.Name.Part!="Extra"&&!Done(x)),
            "favorites"=>For(a).Favorite,
            "arabic"=>a.Any(x=>HasArabic(x)||matcher.Pick(x,For(a))?.Sub.Name.Lang=="ar"),
            _=>true
        });
}
