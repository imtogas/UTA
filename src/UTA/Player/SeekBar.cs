using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using UTA.Ui;

namespace UTA.Player;

public partial class PlayerWindow
{
    internal static double SeekFraction(double x,double width,double thumb=12) =>
        width<=thumb?0:Math.Clamp((x-thumb/2)/(width-thumb),0,1);

    static BitmapSource? PreviewFrame(string path,double seconds)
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
    void ConfigureSeek()
    {
        var stamp=new ToolTip{PlacementTarget=Seek,Placement=PlacementMode.Relative,VerticalOffset=-38,StaysOpen=true,
            Background=Brush("#10171E"),BorderBrush=Brush("#374650"),Padding=new(5)};
        var picture=new Image{Width=224,Height=126,Visibility=Visibility.Collapsed,Stretch=System.Windows.Media.Stretch.Uniform};
        var label=new TextBlock{HorizontalAlignment=HorizontalAlignment.Center,Foreground=Brush("#76EBC2"),FontSize=14,
            Margin=new(5,3,5,2),FontWeight=FontWeights.SemiBold,FlowDirection=FlowDirection.LeftToRight};
        stamp.Content=new StackPanel{Children={picture,label}};
        var delay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(185)};
        int version=0;
        bool busy=false;
        double target=0,x=0;
        string file="";
        void ClearPicture()
        {
            version++;delay.Stop();picture.Source=null;picture.Visibility=Visibility.Collapsed;
            stamp.VerticalOffset=-38;
            target=-1;
        }
        void Position()
        {
            double half=picture.Source==null?41:119;
            stamp.HorizontalOffset=Math.Clamp(x-half,0,Math.Max(0,Seek.ActualWidth-2*half));
            stamp.VerticalOffset=picture.Source==null?-38:-166;
        }
        void Display(BitmapSource frame)
        {
            picture.Source=frame;picture.Visibility=Visibility.Visible;Position();
        }
        void CloseStamp(){ClearPicture();stamp.IsOpen=false;}
        closeSeekStamp=CloseStamp;
        delay.Tick+=async (_,_)=>{
            delay.Stop();
            if(!prefs.SeekPreview||!stamp.IsOpen||dragging||ending||state?.Path!=file||Library.GameMode.Busy)return;
            if(busy){delay.Start();return;}
            busy=true;
            int request=version;
            var path=file;var at=target;
            try
            {
                var frame=await Task.Run(()=>PreviewFrame(path,at));
                if(frame==null||request!=version||!stamp.IsOpen||ending||state?.Path!=path||!prefs.SeekPreview)return;
                if(recentFrames.Count>=18)recentFrames.Remove(recentFrames.Keys.First());
                recentFrames[(int)at]=frame;
                Display(frame);
            }
            catch(Exception ex) when(ex is not OutOfMemoryException){ /* Time alone remains available. */ }
            finally{busy=false;}
        };
        Deactivated+=(_,_)=>CloseStamp();
        Closed+=(_,_)=>ClearPreview();
        double previewAt=double.NaN;
        void Select(MouseEventArgs e)
        {
            var point=e.GetPosition(Seek);
            var timestamp=SeekAt(point.X);
            if(dragging)Seek.Value=timestamp;
            if(state?.Duration is not >0){CloseStamp();return;}
            label.Text=Clock(timestamp);
            x=point.X;
            int second=(int)Math.Floor(timestamp);
            if(!prefs.SeekPreview||dragging||state.Path.Length==0)ClearPicture();
            else if(file!=state.Path||target!=second||!stamp.IsOpen)
            {
                ClearPicture();
                target=second;file=state.Path;
                if(recentFrames.TryGetValue(second,out var cached))Display(cached);
                else delay.Start();
            }
            Position();
            if(!stamp.IsOpen)stamp.IsOpen=true;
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
    void Feedback(string text)=>engine?.Cmd("show-text",text,"850");
    void JumpBy(int seconds)
    {
        if(state is not {Duration:>0} s)return;
        engine?.Cmd("seek",seconds.ToString(System.Globalization.CultureInfo.InvariantCulture),"relative+exact");
        SeekFeedback(s.Time,Math.Clamp(s.Time+seconds,0,s.Duration));
    }
    void SeekFeedback(double from,double to)
    {
        var diff=Math.Round(to-from);
        if(diff!=0)Feedback($"{(diff>0?"▶▶  +":"◀◀  −")}{Clock(Math.Abs(diff))}     •     {Clock(to)}");
    }
    void JumpTo(double seconds)
    {
        engine?.Cmd("seek",Mpv.F(seconds),"absolute+exact");
        if(state!=null)SeekFeedback(state.Time,seconds);
    }
}
