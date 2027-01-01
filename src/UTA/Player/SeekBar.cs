using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using UTA.Ui;

namespace UTA.Player;

public partial class PlayerWindow
{
    internal static double SeekFraction(double x,double width,double thumb=12) =>
        width<=thumb?0:Math.Clamp((x-thumb/2)/(width-thumb),0,1);

    internal static double[] ChapterMarkerFractions(Track[]? chapters,double duration)
    {
        if(chapters is not {Length:>0}||duration<=0)return [];
        return chapters
            .Where(c=>c.Start>0&&c.Start<duration)
            .Select(c=>c.Start/duration)
            .Where(f=>f is >0.004 and <0.996)
            .Order()
            .Distinct()
            .ToArray();
    }

    Track[]? drawnChapters;
    double drawnDuration;
    internal void DrawChapterMarkers(Track[]? chapters=null,double? duration=null)
    {
        if(chapters!=null)drawnChapters=chapters;
        else if(duration==null)drawnChapters=details?.Chapters;
        if(duration!=null)drawnDuration=duration.Value;
        else if(chapters==null)drawnDuration=state?.Duration??0;

        ChapterMarkers.Children.Clear();
        double width=ChapterMarkers.ActualWidth;
        if(width<=4)return;
        foreach(double fraction in ChapterMarkerFractions(drawnChapters,drawnDuration))
        {
            var mark=new Border{
                Width=2,
                Height=7,
                CornerRadius=new(1),
                Background=Brush("#D8E6ED"),
                Opacity=0.72
            };
            Canvas.SetLeft(mark,Math.Round(6+fraction*(width-12))-1);
            Canvas.SetTop(mark,1);
            ChapterMarkers.Children.Add(mark);
        }
    }

    internal static string ChapterAt(Track[]? chapters,double seconds)
    {
        if(chapters is not {Length:>0})return "";
        string found="";
        double best=-1;
        foreach(var chapter in chapters)
        {
            if(chapter.Start>=0&&chapter.Start<=seconds&&chapter.Start>=best)
            {
                best=chapter.Start;
                found=chapter.Title.Trim();
            }
        }
        return found;
    }

    internal static BitmapSource? PreviewFrame(string path,double seconds)
    {
        if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||!File.Exists(path))return null;
        if(new DriveInfo(Path.GetPathRoot(path)!).DriveType!=DriveType.Fixed)return null;
        Engine.Share.ClipTranscoder.Load(AppContext.BaseDirectory);
        using var grab=new Engine.Share.FrameGrabber(path);
        var frame=grab.Grab(seconds,224,exact:false);
        return frame is {Height:<=448}?frame.ToBitmap():null;
    }

    readonly Dictionary<int,BitmapSource> recentFrames=[];
    Action closeSeekStamp=null!;
    void ClearPreview()
    {
        closeSeekStamp();
        recentFrames.Clear();
    }
    internal static Border SeekCard(out Border picture,out TextBlock label,out TextBlock chapterLabel)
    {
        picture=new Border{Height=126,CornerRadius=new(9),Visibility=Visibility.Collapsed,Margin=new(0,0,0,5),
            Background=Glass.Inset,Child=new PhIcon{Kind="film-strip",Size=22,Foreground=Brush("#B9AFBF"),
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
        label=new TextBlock{FontFamily=new("Consolas"),Foreground=Brush("#FFFFFF"),FontSize=15,
            FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,FlowDirection=FlowDirection.LeftToRight};
        chapterLabel=new TextBlock{Foreground=Brush("#E6D9E3"),FontSize=12,TextWrapping=TextWrapping.NoWrap,
            Margin=new(9,0,0,0),VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Right,
            TextTrimming=TextTrimming.CharacterEllipsis,Visibility=Visibility.Collapsed};
        var clock=new StackPanel{Orientation=Orientation.Horizontal,FlowDirection=FlowDirection.LeftToRight};
        clock.Children.Add(new PhIcon{Kind="play",Size=13,Foreground=Brush("#FF7392"),Margin=new(0,0,7,0),VerticalAlignment=VerticalAlignment.Center});
        clock.Children.Add(label);
        var caption=new DockPanel{Height=28,Margin=new(6,0,6,0),FlowDirection=FlowDirection.LeftToRight};
        caption.Children.Add(clock);
        caption.Children.Add(chapterLabel);
        return new Border{Width=236,Child=new StackPanel{Children={picture,caption}},Background=Glass.Popup,
            BorderBrush=Glass.Rim,BorderThickness=new(1),Padding=new(5),CornerRadius=new(14)};
    }

    // WPF's Relative placement tries other corners when a child HWND changes size.
    // Supply just one position, relative to the top of the seek hit area.
    internal static Popup SeekPopup(Slider seek,Border card)=>new(){
        Child=card,PlacementTarget=seek,Placement=PlacementMode.Custom,StaysOpen=true,
        AllowsTransparency=true,PopupAnimation=PopupAnimation.None,IsHitTestVisible=false,Focusable=false,
        FlowDirection=FlowDirection.LeftToRight,
        CustomPopupPlacementCallback=static (size,target,_)=>[
            new CustomPopupPlacement(new Point(0,-size.Height-target.Height*.25),PopupPrimaryAxis.Horizontal)]
    };

    internal static void PositionSeekPopup(Popup stamp,double x,double width)
    {
        var card=(Border)stamp.Child;
        double left=Math.Clamp(x-card.Width/2,0,Math.Max(0,width-card.Width));
        if(stamp.HorizontalOffset!=left)stamp.HorizontalOffset=left;
    }

    // Animate only the painted fill and thumb. Seeking, time labels and bindings
    // always see the exact MPV value, including during drags and large jumps.
    void SmoothProgress(object sender,RoutedPropertyChangedEventArgs<double> e)
    {
        var bar=(ProgressBar)sender;
        if(!bar.IsVisible||!bar.IsLoaded||bar.Template?.FindName("PART_Indicator",bar) is not FrameworkElement fill)return;
        var thumb=bar.TemplatedParent is Slider slider?
            (slider.Template.FindName("PART_Track",slider) as System.Windows.Controls.Primitives.Track)?.Thumb:null;
        double step=e.NewValue-e.OldValue;
        double pixels=bar.ActualWidth*step/Math.Max(.1,bar.Maximum);
        if(!syncing||dragging||e.NewValue<=0||step<=0||step>1.25||pixels>24||state?.Paused!=false||!MotionAllowed)
        {
            if(fill.RenderTransform is ScaleTransform {IsFrozen:false} scale)scale.BeginAnimation(ScaleTransform.ScaleXProperty,null);
            if(thumb?.RenderTransform is TranslateTransform {IsFrozen:false} shift)shift.BeginAnimation(TranslateTransform.XProperty,null);
            return;
        }
        if(fill.RenderTransform is not ScaleTransform {IsFrozen:false} grow)
            fill.RenderTransform=grow=new ScaleTransform();
        var duration=TimeSpan.FromMilliseconds(Math.Clamp(1000*step/Math.Max(.1,state.Speed),55,180));
        double start=Math.Clamp(grow.ScaleX*e.OldValue/e.NewValue,0,1);
        grow.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(start,1,duration){FillBehavior=FillBehavior.Stop});
        if(thumb!=null)
        {
            if(thumb.RenderTransform is not TranslateTransform {IsFrozen:false} move)
                thumb.RenderTransform=move=new TranslateTransform();
            move.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(move.X-pixels,0,duration){FillBehavior=FillBehavior.Stop});
        }
    }

    void ConfigureSeek()
    {
        var card=SeekCard(out var picture,out var label,out var chapterLabel);
        var stamp=SeekPopup(Seek,card);
        GlassLayer? preview=null;
        bool Open()=>preview!=null||stamp.IsOpen;
        ChapterMarkers.SizeChanged+=(_,_)=>DrawChapterMarkers(drawnChapters,drawnDuration);
        var delay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(185)};
        int version=0;
        bool busy=false;
        int target=-1;
        bool showFrames=false;
        string file="";
        void ResetPicture()
        {
            picture.Background=Glass.Inset;
            picture.Child!.Visibility=Visibility.Visible;
        }
        void Display(BitmapSource frame)
        {
            picture.Background=new ImageBrush(frame){Stretch=Stretch.UniformToFill};
            picture.Child!.Visibility=Visibility.Collapsed;
        }
        void CloseStamp()
        {
            version++;delay.Stop();target=-1;
            stamp.IsOpen=false;
            if(preview!=null)
            {
                preview.Dispose();
                preview=null;
                stamp.Child=card;
            }
            ResetPicture();
        }
        closeSeekStamp=CloseStamp;
        delay.Tick+=async (_,_)=>{
            delay.Stop();
            if(!prefs.SeekPreview||!Open()||ending||state?.Path!=file)return;
            if(Library.GameMode.Busy){ResetPicture();return;}
            if(busy){delay.Start();return;}
            busy=true;
            int request=version;
            var path=file;var at=target;
            try
            {
                var frame=await Task.Run(()=>PreviewFrame(path,at));
                if(request!=version||!Open()||ending||state?.Path!=path||!prefs.SeekPreview)return;
                if(frame==null){ResetPicture();return;}
                if(recentFrames.Count>=18)recentFrames.Remove(recentFrames.Keys.First());
                recentFrames[at]=frame;
                Display(frame);
            }
            catch(Exception ex) when(ex is not OutOfMemoryException){if(request==version)ResetPicture();}
            finally{busy=false;}
        };
        Deactivated+=(_,_)=>CloseStamp();
        LocationChanged+=(_,_)=>CloseStamp();
        Seek.SizeChanged+=(_,_)=>CloseStamp();
        Closed+=(_,_)=>ClearPreview();
        double previewAt=double.NaN;
        void Select(MouseEventArgs e)
        {
            var point=e.GetPosition(Seek);
            var timestamp=SeekAt(point.X);
            if(dragging)Seek.Value=timestamp;
            if(state?.Duration is not >0){CloseStamp();return;}
            label.Text=Clock(timestamp);
            var chapter=ChapterAt(details?.Chapters,timestamp);
            chapterLabel.Text=chapter;
            chapterLabel.Visibility=chapter.Length>0?Visibility.Visible:Visibility.Collapsed;
            // Reserve the image slot once per hover. Decoding only repaints it and never
            // resizes or moves the popup, even while crossing a chapter boundary.
            if(!Open())
            {
                showFrames=prefs.SeekPreview&&state.Path.Length>0&&!Library.GameMode.Busy;
                picture.Visibility=showFrames?Visibility.Visible:Visibility.Collapsed;
                card.Width=showFrames||details?.Chapters.Length>0?236:116;
            }
            int second=(int)Math.Floor(timestamp);
            if(showFrames&&(file!=state.Path||target!=second))
            {
                version++;delay.Stop();
                target=second;file=state.Path;
                if(recentFrames.TryGetValue(second,out var cached))Display(cached);
                else
                {
                    if(picture.Background is ImageBrush old)old.Opacity=.45;
                    delay.Start();
                }
            }
            if(floating)
            {
                if(preview==null)
                {
                    stamp.Child=null;
                    preview=new GlassLayer(Shell,card,passThrough:true);
                }
                preview.PlaceAbove(Seek,point.X);
            }
            else
            {
                PositionSeekPopup(stamp,point.X,Seek.ActualWidth);
                if(!stamp.IsOpen)stamp.IsOpen=true;
            }
            Wake();
        }
        Seek.PreviewMouseLeftButtonDown+=(_,e)=>{
            if(engine==null||state?.Duration is not >0)return;
            e.Handled=true;
            Seek.Focus();dragging=true;Seek.CaptureMouse();Select(e);
            // Jump on click, then commit the final target once when a drag ends.
            Commit();
        };
        Seek.PreviewMouseMove+=(_,e)=>Select(e);
        Seek.PreviewMouseLeftButtonUp+=(_,e)=>{
            if(!dragging)return;
            e.Handled=true;Select(e);dragging=false;Commit();
            Seek.ReleaseMouseCapture();
        };
        Seek.LostMouseCapture+=(_,_)=>{if(dragging){dragging=false;Commit();}CloseStamp();};
        Seek.MouseLeave+=(_,_)=>{if(!dragging)CloseStamp();};
        Seek.IsVisibleChanged+=(_,_)=>{if(!Seek.IsVisible)CloseStamp();};
        Seek.PreviewKeyDown+=(_,e)=>{
            if(engine==null||state?.Duration is not >0)return;
            double? value=e.Key switch{
                Key.Left=>Seek.Value-5,Key.Right=>Seek.Value+5,Key.Home=>0,Key.End=>Seek.Maximum,_=>null
            };
            if(value==null)return;
            Seek.Value=Math.Clamp(value.Value,0,Seek.Maximum);Commit();e.Handled=true;
        };
        Seek.ValueChanged+=(_,_)=>{if(dragging)Elapsed.Text=Clock(Seek.Value);};
        void Commit()
        {
            if(dragging)previewAt=Seek.Value;
            else if(Seek.IsMouseCaptured&&Math.Abs(previewAt-Seek.Value)<.03)return;
            Elapsed.Text=Clock(Seek.Value);
            JumpTo(Seek.Value);
        }
    }
    double SeekAt(double x)=>SeekFraction(x,Seek.ActualWidth)*Seek.Maximum;
    // mpv draws on the video surface, without resizing the WPF layout.
    void JumpBy(int seconds)
    {
        if(state is not {Duration:>0} s)return;
        engine?.Cmd("seek",seconds.ToString(System.Globalization.CultureInfo.InvariantCulture),"relative+exact");
        SeekFeedback(s.Time,Math.Clamp(s.Time+seconds,0,s.Duration));
    }
    void SeekFeedback(double from,double to)
    {
        var diff=Math.Round(to-from);
        if(diff!=0)Feedback($"{(diff>0?"+":"−")}{Clock(Math.Abs(diff))}    ·    {Clock(to)}",
            diff>0?"arrow-clockwise":"arrow-counter-clockwise");
    }
    void JumpTo(double seconds)
    {
        engine?.Cmd("seek",Mpv.F(seconds),"absolute+exact");
        if(state!=null)SeekFeedback(state.Time,seconds);
    }
}
