using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using UTA.Library;
using UTA.Player;

namespace UTA.Tests;

public static class WorkspacePreviewTests
{
    [Test]
    public static void Preview_stays_offline_and_can_be_deferred()
    {
        var output=Environment.GetEnvironmentVariable("UTA_UI_TEST_OUTPUT");
        if(string.IsNullOrEmpty(output))Assert.Skip("Requires isolated WPF preview runner");
        Exception? error=null;
        var thread=new Thread(()=>{
            try{Run(output);}
            catch(Exception e){error=e;}
        }){IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if(!thread.Join(24000))throw new TimeoutException("WPF preview");
        if(error!=null)throw error;
    }

    static void Run(string output)
    {
        Assert.True(UTA.Settings.SettingsStore.OwnDataFolder,"Needs isolated data");
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
#pragma warning disable WPF0001
        app.ThemeMode=ThemeMode.Dark;
#pragma warning restore WPF0001
        var w=new PlayerWindow(["--library"]){WindowStartupLocation=WindowStartupLocation.Manual,
            Left=-10000,Top=-10000,Width=1100,Height=755,ShowActivated=false,ShowInTaskbar=false};
        Directory.CreateDirectory(output);
        void Pump(int ms)
        {
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
            timer.Tick+=(_,_)=>{timer.Stop();frame.Continue=false;};
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
        void Shot(string name)
        {
            Pump(300);
            w.UpdateLayout();
            var bmp=new RenderTargetBitmap((int)w.ActualWidth,(int)w.ActualHeight,96,96,PixelFormats.Pbgra32);
            bmp.Render(w);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
            using var file=File.Create(Path.Combine(output,name+".png"));png.Save(file);
        }
        w.Show();Pump(300);
        var hub=w.Shell.Children.OfType<Hub>().Single();
        Assert.True(!w.CanUpdate,"Dev must not install updates");
        w.PreviewUpdate();hub.ReviewUpdate();
        Shot("update-ar");
        w.DeferUpdate();
        Assert.True(w.Deferred,"Defer");
        var p=LocalFiles.Read<PlayerPrefs>(Path.Combine(LocalFiles.Root,"preferences.json"));
        Assert.True(p.UpdateReminderUtc>DateTime.UtcNow.AddHours(23)&&p.DeferredVersion=="2.0.1","Saved reminder");
        w.Section("lang");hub.Open("sources");hub.ReviewUpdate();
        var task=w.PreviewDownload();
        Pump(850);
        Assert.True(w.Received>0 && w.Received<w.Offer!.Bytes,"Progress");
        Shot("progress-en");
        for(int n=0;n<65 && !task.IsCompleted;n++)Pump(100);
        Assert.True(task.IsCompletedSuccessfully&&!w.Updating&&w.Received<0&&w.ReleaseStatus.Contains("verified"),"Simulation");
        Shot("verified");
        w.Width=790;w.Height=560;
        hub.ReviewUpdate();Shot("compact");
        hub.Notify("Library refresh queued");
        Shot("notice");
        w.Close();Pump(400);app.Shutdown();
    }
}
