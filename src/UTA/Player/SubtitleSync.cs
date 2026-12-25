using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using UTA.Engine.Share;
using UTA.Ui;

namespace UTA.Player;

public partial class PlayerWindow
{
    CancellationTokenSource? subtitleJob;
    (string Path,Track Track,SubtitleData Data)? syncCache;
    Action? updateLine;
    void CancelSubtitleJob()
    {
        subtitleJob?.Cancel();subtitleJob?.Dispose();subtitleJob=null;updateLine=null;
    }
    static async Task<SubtitleData?> ReadLines(Playback video,Track track,bool complete,CancellationToken ct,Action<int>? progress=null)
    {
        try{
            return await Task.Run(()=>{
                ClipTranscoder.Load(AppContext.BaseDirectory);
                return SubtitleReader.Read(video.Path,track,video.Duration,Math.Max(0,video.Time-video.SubDelay),ct,complete,progress);
            },ct);
        }
        catch(OperationCanceledException){return null;}
        catch(Exception){return new SubtitleData{Partial=true};}
    }

    async void SyncPane()
    {
        Row("‹  "+TitleFor("tracks"),()=>Switch("tracks"));
        if(state is not {Path.Length:>0} video||details?.Subs.FirstOrDefault(t=>t.Id==video.Sub) is not {} track){
            Label(L("اختر ترجمة أولًا","Select a subtitle first"));return;
        }
        var hint=Label(L("جارٍ قراءة الترجمة…","Reading subtitles…"));
        subtitleJob=new();
        var ct=subtitleJob.Token;
        bool Stale()=>ct.IsCancellationRequested||ending||pane!="sync"||state?.Path!=video.Path||state.Sub!=track.Id;
        var sheet=syncCache is {} cache&&cache.Path==video.Path&&cache.Track==track
            ?cache.Data:await ReadLines(video,track,false,ct);
        if(Stale())return;
        bool loading=sheet is {Partial:true};
        if(loading&&sheet!.Lines.Count==0){
            hint.Text=L("جارٍ قراءة الترجمة كاملة…","Loading full transcript…");
            var initial=new Progress<int>(percent=>{if(!Stale()&&loading)hint.Text=L("قراءة الترجمة","Reading subtitles")+"  "+percent+"%";});
            sheet=await ReadLines(video,track,true,ct,((IProgress<int>)initial).Report);
            if(Stale())return;
            loading=false;
        }
        if(sheet==null||sheet.Lines.Count==0){
            hint.Text=sheet?.Bitmap==true?L("هذه ترجمة مصوّرة. استخدم التأخير اليدوي.","Image subtitles. Adjust delay manually."):
                L("لا توجد سطور نصية هنا. جرّب وقتًا آخر أو ملف SRT أو ASS.","No text here. Try another position or an SRT or ASS file.");
            Row(L("تحديث","Refresh"),DrawPane);return;
        }
        if(!sheet.Partial)syncCache=(video.Path,track,sheet);
        hint.Text=L("اضغط على الجملة عند سماع بدايتها لضبط التوقيت وحفظه لهذا الفيديو.","Click a line as you hear it to align and save it for this video.");
        var searchBox=new Grid{Margin=new(0,4,0,6)};
        var search=new TextBox{Padding=new(32,8,10,8),ToolTip=L("بحث في السطور","Search lines")};
        var searchIcon=new PhIcon{Kind="magnifying-glass",Size=15,Foreground=Brush("#ADB2BD"),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,Margin=new(10,0,10,0),IsHitTestVisible=false};
        var placeholder=new TextBlock{Text=L("ابحث في سطور الترجمة…","Search subtitle lines…"),Foreground=Brush("#8C93A0"),Margin=new(34,0,12,0),VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
        searchBox.Children.Add(search);
        searchBox.Children.Add(searchIcon);
        searchBox.Children.Add(placeholder);
        var count=Label("");
        if(track.Label.Contains("Signs and Songs",StringComparison.OrdinalIgnoreCase))
            hint.Text+=L(" هذا مسار اللافتات والأغاني. للحوار اختر Full Subs."," Signs and Songs is a limited track. Choose Full Subs for dialogue.");
        SettingsTarget.Children.Add(searchBox);
        var now=Label("",true);
        var list=new ListBox{Height=Math.Clamp(Scroll.ActualHeight-440,140,650),Background=Brush("#15171B"),
            BorderThickness=new(0),HorizontalContentAlignment=HorizontalAlignment.Stretch};
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        var template=new FrameworkElementFactory(typeof(DockPanel));
        template.SetValue(FrameworkElement.FlowDirectionProperty,FlowDirection.LeftToRight);
        template.SetValue(FrameworkElement.MarginProperty,new Thickness(2,6,2,6));
        var stamp=new FrameworkElementFactory(typeof(TextBlock));
        stamp.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Time"));
        stamp.SetValue(FrameworkElement.WidthProperty,68d);
        stamp.SetValue(TextBlock.FontSizeProperty,12d);
        stamp.SetValue(UIElement.OpacityProperty,.76);
        var text=new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding("Cue.Text"));
        text.SetBinding(FrameworkElement.FlowDirectionProperty,new System.Windows.Data.Binding("Direction"));
        text.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);
        template.AppendChild(stamp);
        if(sheet.Bitmap){
            searchBox.Visibility=Visibility.Collapsed;
            var image=new FrameworkElementFactory(typeof(Image));
            image.SetBinding(Image.SourceProperty,new System.Windows.Data.Binding("Cue.Image"));
            image.SetValue(Image.StretchProperty,Stretch.Uniform);
            image.SetValue(FrameworkElement.MaxHeightProperty,88d);
            template.AppendChild(image);
        }
        template.AppendChild(text);
        list.ItemTemplate=new DataTemplate{VisualTree=template};
        SettingsTarget.Children.Add(list);
        SyncRow[] Rows(SubtitleData source)=>source.Lines.Select(c=>new SyncRow(c,Clock(c.Start))).ToArray();
        var lines=Rows(sheet);
        list.ItemsSource=lines;
        SyncRow Nearest()=>lines.MinBy(r=>Math.Abs(r.Cue.Start-((state?.Time??0)-(state?.SubDelay??0))))!;
        var nearest=Nearest();
        list.Loaded+=(_,_)=>list.ScrollIntoView(nearest);
        void Fit(object? sender,SizeChangedEventArgs args)=>list.Height=Math.Clamp(Scroll.ActualHeight-440,140,650);
        Scroll.SizeChanged+=Fit;
        list.Unloaded+=(_,_)=>Scroll.SizeChanged-=Fit;
        bool follow=true;
        list.PreviewMouseWheel+=(_,_)=>follow=false;
        list.PreviewMouseDown+=(_,e)=>{
            if(e.OriginalSource is DependencyObject obj&&ItemsControl.ContainerFromElement(list,obj)==null)follow=false;
        };
        int percent=0;
        void Filter(){
            placeholder.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            var q=search.Text.Trim();
            list.ItemsSource=q==""?lines:lines.Where(r=>r.Cue.Text.Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();
            if(q==""&&follow)list.ScrollIntoView(Nearest());
            count.Text=(loading?L("تحميل الترجمة","Loading transcript")+"  "+percent+"%":sheet.Partial?L("قراءة جزئية","Partial transcript"):sheet.Bitmap?L("ترجمة مصوّرة","Image subtitles"):L("بحث في الترجمة","Search transcript"))
                +"    ·    "+list.Items.Count+(q==""?"":" / "+lines.Length);
        }
        search.TextChanged+=(_,_)=>Filter();
        Filter();
        Row(L("متابعة السطر الحالي","Follow current line"),()=>{
            follow=true;search.Clear();list.ScrollIntoView(Nearest());
        });

        double original=video.SubDelay;
        void Align(SyncRow row){
            if(state?.Path!=video.Path||state.Sub!=track.Id)return;
            list.SelectedItem=row;
            engine?.AlignLine(video.Path,track.Id,row.Cue.Start);
        }
        list.PreviewMouseLeftButtonDown+=(_,e)=>{
            if(e.OriginalSource is DependencyObject target&&ItemsControl.ContainerFromElement(list,target) is ListBoxItem{Content:SyncRow row}){
                Align(row);e.Handled=true;
            }
        };
        list.PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Enter&&list.SelectedItem is SyncRow row){Align(row);e.Handled=true;}};
        void Adjust(double delay)=>engine?.TrackOption("sub-delay",Mpv.F(delay));
        Pair("− 0.1 s",()=>Adjust((state?.SubDelay??0)-.1),"+ 0.1 s",()=>Adjust((state?.SubDelay??0)+.1));
        Pair(L("تشغيل / إيقاف","Play / pause"),Toggle,L("تراجع","Undo"),()=>Adjust(original));
        Pair(L("انتقل للسطر","Jump to line"),()=>{
            if(list.SelectedItem is SyncRow row)JumpTo(Math.Max(0,row.Cue.Start+(state?.SubDelay??0)));
        },L("تصفير","Reset"),()=>Adjust(0));

        int currentIndex=-1;
        updateLine=()=>{
            if(state==null)return;
            double at=state.Time-state.SubDelay;
            int lo=0,hi=lines.Length;
            while(lo<hi){
                int mid=(lo+hi)/2;
                if(lines[mid].Cue.Start<=at)lo=mid+1;else hi=mid;
            }
            int index=lo>0&&lines[lo-1].Cue.End>=at?lo-1:-1;
            if(currentIndex!=index){
                if(currentIndex>=0&&list.ItemContainerGenerator.ContainerFromItem(lines[currentIndex]) is ListBoxItem previous)
                    previous.ClearValue(Control.ForegroundProperty);
                currentIndex=index;
                if(index>=0&&follow&&search.Text.Length==0&&!list.IsMouseOver)list.ScrollIntoView(lines[index]);
            }
            if(index>=0&&list.ItemContainerGenerator.ContainerFromItem(lines[index]) is ListBoxItem active)
                active.Foreground=Brush("#65DFB2");
            now.Text=Clock(state.Time)+"    ·    "+L("التأخير","Delay")+"   "+state.SubDelay.ToString("+0.00;-0.00;0.00")+" s";
        };
        updateLine();
        if(!loading)return;
        IProgress<int> progress=new Progress<int>(value=>{
            if(Stale()||!loading||percent==value)return;
            percent=value;
            count.Text=L("تحميل الترجمة","Loading transcript")+"  "+percent+"%    ·    "+list.Items.Count;
        });
        var full=await ReadLines(video,track,true,ct,progress.Report);
        if(Stale())return;
        loading=false;
        if(full is {Partial:false,Lines.Count:>0}){
            var selected=(list.SelectedItem as SyncRow)?.Cue;
            sheet=full;
            syncCache=(video.Path,track,full);
            lines=Rows(full);
            currentIndex=-1;
            Filter();
            if(selected!=null)list.SelectedItem=lines.FirstOrDefault(r=>r.Cue==selected);
            updateLine?.Invoke();
        }else{
            Filter();Row(L("إعادة المحاولة","Retry loading transcript"),DrawPane);
        }
    }
    sealed record SyncRow(SubtitleLine Cue,string Time)
    {
        public FlowDirection Direction=>Cue.Text.Any(c=>c is >= '\u0590' and <= '\u08ff')?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
    }
}
