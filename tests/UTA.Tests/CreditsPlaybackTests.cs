using System.Windows;
using System.Windows.Interop;
using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using UTA.Player;

namespace UTA.Tests;

public static class CreditsPlaybackTests
{
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
    [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr hwnd,int index);
    [DllImport("user32.dll")] static extern IntPtr ChildWindowFromPointEx(IntPtr hwnd,System.Drawing.Point point,uint flags);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [Test]
    public static void Pause_clock_never_reports_negative_or_unknown_time()
    {
        Assert.Equal("1:04:02",PlayerWindow.RemainingTime(3902,60));
        Assert.Equal("00:01",PlayerWindow.RemainingTime(42,41.9));
        Assert.Equal("00:00",PlayerWindow.RemainingTime(20,31));
        Assert.Equal("",PlayerWindow.RemainingTime(0,20));
    }

    [Test]
    public static void Countdown_resizes_the_live_surface_and_cancel_restores_it()=>TestKit.OnSta(()=>{
        var sample=Environment.GetEnvironmentVariable("UTA_EPISODE_SAMPLE");
        if(string.IsNullOrWhiteSpace(sample)||Environment.GetEnvironmentVariable("UTA_TEST_MPV")!="1")
            Assert.Skip("Requires MPV and a short synthetic video");
        Assert.True(UTA.Settings.SettingsStore.OwnDataFolder,"Needs isolated data");
        if(Application.Current==null)_=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        Directory.CreateDirectory(LocalFiles.Root);
        File.WriteAllText(Path.Combine(LocalFiles.Root,"mpv.conf"),"ao=null\nmute=yes\n");
        string root=TestKit.Folder();
        string[] files=[Path.Combine(root,"Sample - Episode 2.mkv"),Path.Combine(root,"Sample - Episode 3.mkv")];
        foreach(var path in files)File.Copy(sample!,path);
        var w=new PlayerWindow(["--library"]){Left=-10000,Top=-10000,WindowStartupLocation=WindowStartupLocation.Manual,
            Width=1120,Height=740,ShowInTaskbar=false,ShowActivated=false};
        w.PrefsForTest.Next=true;
        w.PrefsForTest.Mute=true;
        w.PrefsForTest.Volume=0;
        w.PrefsForTest.CloseToTray=false;
        void Wait(Func<bool> ready,string name)
        {
            long deadline=Environment.TickCount64+8000;
            while(!ready()&&Environment.TickCount64<deadline)
            {
                var frame=new DispatcherFrame();
                var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(50)};
                timer.Tick+=(_,_)=>{timer.Stop();frame.Continue=false;};
                timer.Start();
                Dispatcher.PushFrame(frame);
            }
            Assert.True(ready(),name);
        }
        try
        {
            w.Show();
            w.Play(new PlayRequest(files));
            Wait(()=>w.Seek.Maximum>1&&w.Seek.Value>0,"MPV clock advances");
            Assert.Equal("Sample",w.FileTitle.Text,"Clean playback title");
            Assert.True(w.EpisodeTitle.Text.Contains("2")&&w.EpisodeCaption.Visibility==Visibility.Visible,"Separate episode caption");
            Assert.True(w.TopBar.Parent!=w.Shell&&w.TimePair.Visibility==Visibility.Visible,"Windowed overlay");
            Assert.True(w.Screen.ActualHeight==w.Shell.ActualHeight,"Video fills client height");
            var owner=new WindowInteropHelper(w).Handle;
            // The offscreen player auto-hides its chrome while the pointer is outside.
            void WakePlayer()
            {
                w.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(w),0,Key.F24)
                    {RoutedEvent=Keyboard.PreviewKeyDownEvent});
                w.TopBar.UpdateLayout();w.Transport.UpdateLayout();
            }
            WakePlayer();
            var viewportBounds=w.Host.Child!.Controls[0].Bounds;
            void CheckLayer(FrameworkElement control)
            {
                var handle=((HwndSource)PresentationSource.FromVisual(control)).Handle;
                Assert.True(GetAncestor(handle,2)==owner&&handle!=owner,$"{control.Name} child of shared HWND");
                Assert.True(IsWindowVisible(handle),$"{control.Name} HWND visible ({control.Visibility}, {control.IsVisible})");
                Assert.True((GetWindowLongW(handle,-20)&0x80000)!=0,"Per-pixel glass");
                var relative=control.PointToScreen(new Point())-w.Shell.PointToScreen(new Point());
                var dpi=System.Windows.Media.VisualTreeHelper.GetDpi(w.Shell);
                var far=control.PointToScreen(new Point(control.ActualWidth,control.ActualHeight))-w.Shell.PointToScreen(new Point());
                Assert.True(Math.Min(relative.X,far.X)>=-1&&relative.Y>=-1&&Math.Max(relative.X,far.X)<=w.Shell.ActualWidth*dpi.DpiScaleX+2&&
                    far.Y<=w.Shell.ActualHeight*dpi.DpiScaleY+2,"Controls inside player");
                // The origin of a right-to-left pane is the right edge.
                var center=new System.Drawing.Point((int)((relative.X+far.X)/2),(int)((relative.Y+far.Y)/2));
                Assert.True(ChildWindowFromPointEx(owner,center,1)==handle,$"{control.Name} above video");
                Assert.True(control.TryFindResource("Bare")!=null,"Inherited window resources");
                if(control==w.TopBar)Assert.True(Math.Abs(relative.Y)<=1&&Math.Abs(relative.X)<=1,"Header pinned to player origin");
                Assert.True(w.Host.Child.Controls[0].Bounds==viewportBounds,"Stable native video bounds");
            }
            CheckLayer(w.TopBar);CheckLayer(w.Seek);
            Wait(()=>!IsWindowVisible(((HwndSource)PresentationSource.FromVisual(w.TopBar)).Handle),"Pointer-out hides chrome");
            Assert.True(w.Host.Child.Controls[0].Bounds==viewportBounds,"Video stable while hidden");
            w.Left-=340;w.Top+=125;
            WakePlayer();
            w.UpdateLayout();
            CheckLayer(w.TopBar);CheckLayer(w.Seek);
            void ClickPlay()=>((Button)w.Buttons.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ClickPlay();
            Wait(()=>w.SharedTitle.Opacity==0,"Paused information replaces the title");
            var pause=w.Shell.Children.OfType<GlassLayer>().Single(x=>x.Child is PlayerWindow.PauseCard).Child;
            pause.UpdateLayout();
            CheckLayer(pause);
            var pauseHandle=((HwndSource)PresentationSource.FromVisual(pause)).Handle;
            Assert.True((GetWindowLongW(pauseHandle,-20)&0x20)!=0,"Mouse input passes through the pause card");
            ClickPlay();
            Wait(()=>w.SharedTitle.Opacity==1&&!IsWindowVisible(pauseHandle),"Resuming restores the title");
            WakePlayer();
            var card=PlayerWindow.SeekCard(out var picture,out var clock,out _);
            picture.Visibility=Visibility.Visible;
            clock.Text="00:12";
            using(var preview=new GlassLayer(w.Shell,card,passThrough:true))
            {
                double? y=null;
                foreach(var x in new[]{0d,w.Seek.ActualWidth/2,w.Seek.ActualWidth})
                {
                    preview.PlaceAbove(w.Seek,x);
                    card.UpdateLayout();
                    CheckLayer(card);
                    var point=card.PointToScreen(new Point(0,card.ActualHeight));
                    Assert.True(point.Y<w.Seek.PointToScreen(new Point()).Y,"Preview above progress bar");
                    Assert.True(y==null||Math.Abs(point.Y-y.Value)<1,"Stable preview");
                    y=point.Y;
                }
            }
            var tools=(StackPanel)((Border)w.Actions.Children[0]).Child;
            foreach(int i in new[]{0,1,2,3})
            {
                ((Button)tools.Children[i]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                w.Side.UpdateLayout();
                Assert.True(w.Side.IsVisible&&w.Pane.Children.Count>0,"Shared choices");
                CheckLayer(w.Side);
            }
            w.Pane.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(w.Pane),0,Key.Escape)
                {RoutedEvent=Keyboard.PreviewKeyDownEvent});
            w.UpdateLayout();
            Assert.True(!w.Side.IsVisible&&w.Screen.ActualHeight==w.Shell.ActualHeight,"Menu closes without resizing video");
            for(int i=0;i<12&&w.Seek.Maximum-w.Seek.Value>10;i++)
            {
                double start=w.Seek.Value;
                w.Seek.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(w),0,Key.Right)
                    {RoutedEvent=Keyboard.PreviewKeyDownEvent});
                Wait(()=>w.Seek.Value>start+3,"Seek forward");
            }
            Wait(()=>w.Credits.IsVisible&&w.CancelFollowing.Visibility==Visibility.Visible,"End card during real playback");
            var viewport=w.Host.Child!;
            var video=viewport.Controls[0];
            w.UpdateLayout();
            Assert.True(video.Width>0&&video.Bounds==viewport.ClientRectangle,"Native surface fits the small player");
            double small=video.Width,position=w.Seek.Value;
            Wait(()=>w.Seek.Value>position+.12,"Playback continues in the card");
            w.CancelFollowing.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Wait(()=>!w.Credits.IsVisible&&video.Width>small*1.5,"Cancellation restores video");
            Assert.True(!w.EpisodeActions.IsVisible&&w.PrefsForTest.Next,"Cancellation applies to this episode only");
        }
        finally
        {
            w.Close();
            Wait(()=>!w.IsLoaded,"Closed player");
        }
    });
}
