using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using UTA.Player;

namespace UTA.Tests;

public static class CreditsPlaybackTests
{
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
