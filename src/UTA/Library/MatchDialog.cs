using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace UTA.Library;
internal sealed partial class Hub
{
    void Candidates(Asset[] a)
    {
        if(Player.WorkspaceDialog.Present(MatchWindow(a))==true&&!ending)Reload();
    }
    internal Window MatchWindow(Asset[] a)
    {
        var key=a[0].Show;
        var current=db.For(key);
        var win=new Window{Owner=Owner,Title=L("بحث عن معلومات","Search Metadata"),Width=Math.Min(760,Owner.ActualWidth),
            Height=Math.Min(720,Owner.ActualHeight),MinWidth=520,MinHeight=410,Background=Ui.Glass.Popup,Foreground=Brushes.White,
            FontFamily=Owner.FontFamily,FlowDirection=body.FlowDirection,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        foreach(var type in new[]{typeof(Button),typeof(TextBox),typeof(ComboBox)})
            if(Owner.TryFindResource(type) is Style style)win.Resources[type]=style;
        var frame=new DockPanel{Margin=new(20)};
        win.Content=frame;
        void Top(UIElement el){DockPanel.SetDock(el,Dock.Top);frame.Children.Add(el);}
        TextBlock NameLine(string value,double size,string color,bool bold=false)
        {
            var line=T(value,size,color,bold);
            if(!value.Any(c=>c is >= '\u0590' and <= '\u08FF')){
                line.FlowDirection=FlowDirection.LeftToRight;
                line.TextAlignment=body.FlowDirection==FlowDirection.RightToLeft?TextAlignment.Right:TextAlignment.Left;
            }
            return line;
        }
        Top(NameLine(TitleOf(a),22,"#FFFFFF",true));
        CancellationTokenSource? pending=null;
        bool saving=false;
        if(current.Pinned is {} pin)
        {
            var pinnedRow=new DockPanel{Margin=new(0,2,0,4)};
            var unpin=Btn(L("فك التثبيت","Clear match"),()=>{
                if(saving)return;
                pending?.Cancel();
                Metadata.Unpin(db,key);
                if(db.Options.Online)index.Fetch();
                if(win.IsVisible)
                    try{win.DialogResult=true;}catch(InvalidOperationException){win.Close();}
            });
            unpin.Background=Brushes.Transparent;
            unpin.BorderBrush=B("#46515F");
            unpin.BorderThickness=new(1);
            unpin.Padding=new(10,5,10,5);
            unpin.ToolTip=L("إلغاء المطابقة اليدوية والرجوع للبحث التلقائي","Remove manual match and return to automatic matching");
            DockPanel.SetDock(unpin,Dock.Right);
            pinnedRow.Children.Add(unpin);
            var pinLabel=T($"{pin.Provider}  ·  {pin.Title}  ({pin.Year})",14,mint);
            pinLabel.VerticalAlignment=VerticalAlignment.Center;
            pinnedRow.Children.Add(pinLabel);
            Top(pinnedRow);
        }
        Top(T(L("يرسل البحث العنوان للمصدر المختار. يُحفظ اختيارك بعد إعادة الفحص.","Search sends the title to the selected source. Your match stays linked after rescans."),13,muted));
        var bar=new DockPanel{Margin=new(0,10,0,6)};
        Top(bar);
        string[] ids=["Kitsu","TVmaze","movie","tv"];
        var source=new ComboBox{ItemsSource=new[]{"Kitsu","TVmaze","TMDB · Movie","TMDB · TV"},MinWidth=140,
            SelectedIndex=a[0].Kind switch{"anime"=>0,"movies"=>2,_=>1},VerticalAlignment=VerticalAlignment.Center};
        var field=new TextBox{Text=TitleOf(a),MaxLength=240,Margin=new(8,0,4,0),VerticalContentAlignment=VerticalAlignment.Center};
        var search=Btn(L("بحث","Search"),()=>{},true);
        DockPanel.SetDock(search,Dock.Right);
        bar.Children.Add(search);bar.Children.Add(source);bar.Children.Add(field);
        var info=T(Description(current.Issue),13,muted);
        Top(info);
        var rows=new StackPanel();
        var scrollResults=new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        frame.Children.Add(scrollResults);
        search.Click+=(_,_)=>Find();
        win.Closing+=(_,e)=>{if(saving&&!ending&&win.DialogResult!=true)e.Cancel=true;};
        win.Closed+=(_,_)=>pending?.Cancel();
        win.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Escape&&!saving)win.Close();
            if(e.Key==Key.Enter&&field.IsKeyboardFocused){e.Handled=true;Find();}
        };
        win.ContentRendered+=(_,_)=>{
            field.Focus();field.SelectAll();
            if(current.Candidates.Count>0)ShowResults(current.Candidates,false);
        };
        async void Find()
        {
            if(saving||!search.IsEnabled||string.IsNullOrWhiteSpace(field.Text))return;
            pending?.Cancel();
            using var request=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            pending=request;
            bar.IsEnabled=false;
            rows.Children.Clear();
            info.Text=L("جارٍ البحث…","Searching…");
            try
            {
                FetchIssue issue=FetchIssue.None;
                var results=await Metadata.Search(field.Text.Trim(),false,request.Token,report:v=>issue=v,provider:ids[source.SelectedIndex]);
                if(request.IsCancellationRequested)return;
                if(results.Count==0)info.Text=Description(issue);
                else ShowResults(results,true);
            }
            catch(Exception e){if(!request.IsCancellationRequested)info.Text=Description(Metadata.Classify(e));}
            finally{if(pending==request)pending=null;bar.IsEnabled=true;}
        }
        async void ShowResults(List<MatchOption> results,bool online)
        {
            pending?.Cancel();
            using var previews=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            pending=previews;
            info.Text=(online?L("النتائج","Results"):L("اقتراحات محفوظة","Saved suggestions"))+"  ·  "+results.Count;
            scrollResults.ScrollToTop();
            var images=new List<(Border Tile,string Url)>();
            foreach(var item in results)
            {
                var row=new DockPanel();
                var image=new Border{Width=76,Height=114,CornerRadius=new(6),Background=B(navy),Margin=new(0,0,12,0)};
                row.Children.Add(image);
                var match=Btn(L("ربط","Match"),()=>Apply(item),true);
                match.Tag=item;match.VerticalAlignment=VerticalAlignment.Center;
                DockPanel.SetDock(match,Dock.Right);row.Children.Add(match);
                var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                row.Children.Add(text);
                text.Children.Add(NameLine(item.Title,17,"#FFFFFF",true));
                if(item.Original!=""&&item.Original!=item.Title)text.Children.Add(NameLine(item.Original,13,muted));
                var details=new[]{item.Provider,item.Year,item.Type,item.Count>0?item.Count+L(" حلقة"," episodes"):"",Metadata.Rating(item.Score)};
                var facts=new WrapPanel();
                foreach(var fact in details.Where(x=>!string.IsNullOrEmpty(x))){
                    var label=NameLine(fact!,13,mint);
                    label.Margin=new(0,4,12,0);
                    facts.Children.Add(label);
                }
                text.Children.Add(facts);
                rows.Children.Add(Tile(row));
                if(item.Preview!="")images.Add((image,item.Preview));
            }
            foreach(var (tile,url) in images)
            {
                if(previews.IsCancellationRequested)break;
                try
                {
                    var file=online?await Metadata.Art(db,url,previews.Token):Metadata.ArtPath(db,url);
                    if(!previews.IsCancellationRequested&&file!="")LoadImage(tile,[file],160,null);
                }
                catch(Exception){ /* A missing preview must not prevent matching. */ }
            }
            if(pending==previews)pending=null;
        }
        async void Apply(MatchOption item)
        {
            if(saving)return;
            saving=true;pending?.Cancel();
            using var request=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            pending=request;
            bar.IsEnabled=rows.IsEnabled=false;
            info.Text=L("جارٍ ربط العمل…","Linking title…");
            try
            {
                await Metadata.Match(db,key,item,request.Token);
                saving=false;
                if(win.IsVisible)win.DialogResult=true;
            }
            catch(Exception e){if(!request.IsCancellationRequested)info.Text=Description(Metadata.Classify(e));}
            finally{pending=null;saving=false;bar.IsEnabled=rows.IsEnabled=true;}
        }
        return win;
    }
}
