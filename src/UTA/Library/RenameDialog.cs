using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace UTA.Library;
internal sealed partial class Hub
{
    void RenameEpisodes(Asset[] title)
    {
        if(Owner.VideoActive){Notify(L("أغلق الفيديو أولًا","Close the video first"),true);return;}
        if(Player.WorkspaceDialog.Present(RenameWindow(title))==true){selected=null;Reload();}
    }
    internal Window RenameWindow(Asset[] title)
    {
        var key=title[0].Show;
        var seasons=title.Where(EpisodeRename.Regular).Select(x=>(int?)x.Name.Season).Distinct().Order().Prepend(null).ToArray();
        var undo=db.Get<RenameUndo>(key);
        var win=new Window{Owner=Owner,Title=L("إعادة تسمية الحلقات","Rename Episodes"),Width=Math.Min(850,Owner.ActualWidth),
            Height=Math.Min(690,Owner.ActualHeight),MinWidth=480,MinHeight=420,Background=Ui.Glass.Popup,Foreground=Brushes.White,
            FontFamily=Owner.FontFamily,FlowDirection=body.FlowDirection,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        foreach(var type in new[]{typeof(Button),typeof(TextBox),typeof(ComboBox)})
            if(Owner.TryFindResource(type) is Style style)win.Resources[type]=style;
        if(Owner.TryFindResource("PreferenceSwitch") is Style toggleStyle)win.Resources["PreferenceSwitch"]=toggleStyle;
        var frame=new DockPanel{Margin=new(20)};
        win.Content=frame;
        void DockAt(UIElement el,Dock where=Dock.Top){DockPanel.SetDock(el,where);frame.Children.Add(el);}
        DockAt(T(TitleOf(title),22,"#FFFFFF",true));
        var guidance=T(L("اسحب لترتيب الحلقات. الترقيم متتابع ويغلق الفجوات. لن تُعدّل الترجمات أو الإضافات أو الحلقات المزدوجة.",
            "Drag to reorder. Consecutive numbers close gaps. Subtitles, extras and multi-episode files stay untouched."),14,muted);
        string dragHint=guidance.Text;
        DockAt(guidance);
        var bar=new WrapPanel();DockAt(bar);
        var season=new ComboBox{ItemsSource=seasons.Select(s=>s==null?L("الكل","All"):s<0?L("ترقيم مطلق","Absolute"):L("الموسم ","Season ")+s).ToArray(),
            SelectedIndex=Math.Max(0,Array.IndexOf(seasons,selected)),MinWidth=120};
        var format=new ComboBox{ItemsSource=new[]{"Episode 1","S01E01"},SelectedIndex=0,MinWidth=126};
        var first=new TextBox{Width=78};var number=new TextBox{Width=68};
        void Field(string name,Control element){
            var group=new StackPanel{Margin=new(4)};
            group.Children.Add(T(name,13,muted));element.MinHeight=36;group.Children.Add(element);bar.Children.Add(group);
        }
        Field(L("المجموعة","Group"),season);Field(L("النمط","Format"),format);
        Field(L("البداية","Start at"),first);Field(L("الموسم","Season"),number);
        var manual=new CheckBox{Content=L("تحديد متعدد بترتيب النقر","Multi-select · click order"),Margin=new(6,8,6,4),VerticalAlignment=VerticalAlignment.Bottom};
        if(win.TryFindResource("PreferenceSwitch") is Style switchStyle)manual.Style=switchStyle;
        bar.Children.Add(manual);
        List<Asset[]> picks=[];
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        DockAt(actions,Dock.Bottom);
        var status=T("",13,mint);DockAt(status,Dock.Bottom);
        var list=new ListBox{AllowDrop=true,Background=Brushes.Transparent,Foreground=Brushes.White,BorderThickness=new(0),
            HorizontalContentAlignment=HorizontalAlignment.Stretch,FlowDirection=FlowDirection.LeftToRight};
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        frame.Children.Add(list);
        List<Asset[]> slots=[];
        EpisodeMove[] moves=[];
        bool reverse=false,busy=false;
        win.Closing+=(_,e)=>e.Cancel=busy;
        async void Apply(){
            if(busy||moves.Length==0)return;
            busy=true;frame.IsEnabled=false;
            try{
                await index.Exclusive(()=>EpisodeRename.Apply(db,key,moves,reverse));
                busy=false;win.DialogResult=true;
            }catch(Exception ex){busy=false;frame.IsEnabled=true;status.Text=ex.Message;}
        }
        var apply=Btn(L("تطبيق الأسماء","Apply names"),Apply,true);
        Button toggle=null!,clear=null!;
        toggle=Btn(L("معاينة التراجع","Preview undo"),()=>{reverse=!reverse;bar.IsEnabled=!reverse;Preview();});
        clear=Btn(L("مسح التحديد","Clear selection"),()=>{picks.Clear();Preview();});
        actions.Children.Add(clear);
        if(undo!=null)actions.Children.Add(toggle);
        actions.Children.Add(Btn(L("إلغاء","Cancel"),win.Close));actions.Children.Add(apply);
        void Preview(){
            bool picking=manual.IsChecked==true&&!reverse;
            guidance.Text=reverse?L("راجع الأسماء الأصلية قبل التراجع.","Review original filenames before undoing."):
                picking?L("اضغط الحلقات بالترتيب المطلوب. اضغط مرة أخرى لإلغاء التحديد. تتغير أسماء الملفات المحددة فقط.",
                    "Click episodes in playback order. Click again to deselect. Only selected files will be renamed."):dragHint;
            clear.Visibility=picking?Visibility.Visible:Visibility.Collapsed;
            clear.IsEnabled=picks.Count!=0;
            list.Items.Clear();apply.IsEnabled=false;
            toggle.Content=reverse?L("العودة","Back"):L("معاينة التراجع","Preview undo");
            apply.Content=reverse?L("تراجع عن آخر دفعة","Undo last batch"):L("تطبيق الأسماء","Apply names");
            number.IsEnabled=format.SelectedIndex==1;
            try{
                int.TryParse(first.Text,out var start);int.TryParse(number.Text,out var target);
                var ordered=picking?picks:slots;
                moves=reverse?undo!.Reverse:EpisodeRename.Plan(ordered,start,format.SelectedIndex==1?target:(seasons[season.SelectedIndex]??-1),format.SelectedIndex==1);
                var names=moves.ToDictionary(m=>m.From,StringComparer.OrdinalIgnoreCase);
                void Item(IEnumerable<string> paths){
                    var row=new StackPanel();
                    foreach(var path in paths){
                        row.Children.Add(T(Path.GetFileName(path),13,muted));
                        if(names.TryGetValue(path,out var m))
                            row.Children.Add(T((picking?$"#{m.Number}   ":"")+"→  "+Path.GetFileName(m.To),15,mint,true));
                        else
                        {
                            var selectHint=T(L("اضغط للاختيار","Click to select"),13,muted);
                            selectHint.FlowDirection=body.FlowDirection;
                            row.Children.Add(selectHint);
                        }
                        row.ToolTip=Path.GetDirectoryName(path);
                    }
                    list.Items.Add(Tile(row));
                }
                if(reverse)foreach(var m in moves)Item([m.From]);
                else foreach(var slot in slots)Item(slot.Select(a=>a.Path));
                if(picking&&picks.Count==0){
                    status.Text=L("اضغط الحلقات بالترتيب المطلوب. اضغط ثانية لإلغاء الاختيار.","Click episodes in order. Click again to deselect. Only selected files change.");
                    return;
                }
                EpisodeRename.Validate(moves);
                int changes=moves.Count(m=>m.From!=m.To);
                status.Text=picking?L($"المحدد {picks.Count} من {slots.Count} · ستُسمى الملفات المحددة فقط.",$"{picks.Count} of {slots.Count} selected · Only selected files change."):(!reverse&&seasons[season.SelectedIndex]==null?
                    L($"كل الحلقات · {slots.Count} بترقيم متتابع. ",$"All · {slots.Count} episodes in one sequence. "):"")+changes+L(" ملف سيتغيّر اسمه على القرص. يمكن التراجع عن آخر دفعة للعمل."," files will change on disk. Undo covers the last batch for this title.");
                apply.IsEnabled=changes>0;
            }catch(Exception ex){status.Text=ex.Message;}
        }
        void Group(){
            picks.Clear();
            var group=seasons[season.SelectedIndex];
            slots=EpisodeRename.Slots(title,group);
            number.Text=Math.Max(group??1,1).ToString();
            first.Text=group==null||manual.IsChecked==true?"1":slots[0][0].Name.Episode.ToString();
            Preview();
        }
        // Accept only the in-process gesture initiated by this list.
        int moving=-1;
        int Index(object source)=>source is DependencyObject d&&ItemsControl.ContainerFromElement(list,d) is ListBoxItem row?
            list.ItemContainerGenerator.IndexFromContainer(row):-1;
        Point origin=default;int drag=-1;
        manual.Checked+=(_,_)=>{first.Text="1";Preview();};
        manual.Unchecked+=(_,_)=>{picks.Clear();Preview();};
        list.PreviewMouseLeftButtonDown+=(_,e)=>{
            origin=e.GetPosition(list);drag=Index(e.OriginalSource);
            if(reverse||manual.IsChecked!=true||drag<0)return;
            e.Handled=true;
            var clicked=slots[drag];drag=-1;
            if(!picks.Remove(clicked))picks.Add(clicked);
            var scroll=UiScroll(list);
            double offset=scroll?.VerticalOffset??0;
            Preview();
            scroll?.ScrollToVerticalOffset(offset);
        };
        static ScrollViewer? UiScroll(DependencyObject node){
            if(node is ScrollViewer viewer)return viewer;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                if(UiScroll(VisualTreeHelper.GetChild(node,i)) is {} found)return found;
            return null;
        }
        list.PreviewMouseMove+=(_,e)=>{
            if(reverse||drag<0||e.LeftButton!=MouseButtonState.Pressed||(e.GetPosition(list)-origin).Length<6)return;
            moving=drag;drag=-1;
            try{DragDrop.DoDragDrop(list,new DataObject("UTA.Episode",moving),DragDropEffects.Move);}
            finally{moving=-1;}
        };
        list.Drop+=(_,e)=>{
            int to=Index(e.OriginalSource);
            int from=moving;
            if(reverse||to<0||from<0||from>=slots.Count||from==to)return;
            var item=slots[from];slots.RemoveAt(from);slots.Insert(to,item);Preview();list.SelectedIndex=to;list.ScrollIntoView(list.SelectedItem);
        };
        season.SelectionChanged+=(_,_)=>Group();format.SelectionChanged+=(_,_)=>Preview();
        first.TextChanged+=(_,_)=>Preview();number.TextChanged+=(_,_)=>Preview();
        Group();
        return win;
    }
}
