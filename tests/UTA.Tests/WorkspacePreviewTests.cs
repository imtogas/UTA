using System.Windows;
using System.Windows.Controls;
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
        var fixtures=Environment.GetEnvironmentVariable("UTA_PLAYER_FIXTURES");
        if(fixtures!=null)
        {
            fixtures=Path.GetFullPath(fixtures);
            Directory.CreateDirectory(LocalFiles.Root);
            File.WriteAllText(Path.Combine(LocalFiles.Root,"mpv.conf"),"ao=null\nmute=yes\n");
            LocalFiles.Write(Path.Combine(LocalFiles.Root,"preferences.json"),new PlayerPrefs{Mute=true,Volume=0});
        }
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
        w.Width=1100;w.Height=760;
        string root=Path.Combine(LocalFiles.Root,"Example");
        var path=Path.Combine(root,"Night Sky S01E01.mkv");
        using(var db=new Catalog(LocalFiles.Root))
        {
            Directory.CreateDirectory(root);
            db.Put("main",new Options{Roots=[new(root,"auto","Demo")],Automatic=false,Pause=true,HideSpoilers=false});
            string[] names=["Night Sky","Drift","The Crossing","Harbor","Station","Solstice"];
            for(int i=0;i<names.Length;i++)
            {
                var name=names[i];
                var art=Metadata.ArtPath(db,name);
                Directory.CreateDirectory(Path.GetDirectoryName(art)!);
                var visual=new DrawingVisual();
                using(var dc=visual.RenderOpen())
                {
                    Color[] tones=[Colors.Coral,Colors.SteelBlue,Colors.DarkCyan,Colors.SlateBlue,Colors.Peru,Colors.IndianRed];
                    dc.DrawRectangle(new LinearGradientBrush(Colors.MidnightBlue,tones[i],76),null,new Rect(0,0,800,450));
                    dc.DrawEllipse(Brushes.PeachPuff,null,new Point(580,180),67,67);
                    dc.DrawGeometry(Brushes.MidnightBlue,null,Geometry.Parse("M0,340 L170,280 320,365 500,260 650,320 800,230 800,450 0,450 Z"));
                }
                var artBmp=new RenderTargetBitmap(800,450,96,96,PixelFormats.Pbgra32);
                artBmp.Render(visual);
                var jpeg=new JpegBitmapEncoder();jpeg.Frames.Add(BitmapFrame.Create(artBmp));
                using(var stream=File.Create(art))jpeg.Save(stream);
                for(int n=1;n<=3;n++)
                {
                    string item=Path.Combine(root,$"{name} S01E{n:00}.mkv");
                    var file=new Asset(item,root,"series",1,1,DateTime.UtcNow,MediaName.Parse(item,"series"));
                    db.Put(item,file);
                    if(i<3&&n==1)new ViewingHistory(db,root).Log(item,300+i*205,1440,false);
                    db.Put(file.Show,new Work{Title=name,Later=i==0,Data=new Meta(name,"","A late-night radio signal brings two strangers together above the city.","2026","","","",24,1,3,name,name,"",[],
                        [new(1,1,"The Signal",24,name,""),new(1,2,"Above the City",24,name,""),new(1,3,"A New Frequency",24,name,"")])});
                }
            }
        }
        w.Width=1360;w.Height=900;
        hub.Open("home");Shot("home22");
        using(var previewDb=new Catalog(LocalFiles.Root)){
            var title=previewDb.Recognized().Where(a=>a.Name.Title=="Night Sky").ToArray();
            title=title.Select(a=>{
                File.WriteAllText(a.Path,"preview");
                var info=new FileInfo(a.Path);
                return a with{Stamp=info.LastWriteTimeUtc.Ticks,Size=info.Length};
            }).ToArray();
            var dialog=hub.RenameWindow(title);
            dialog.WindowStartupLocation=WindowStartupLocation.Manual;
            dialog.Left=-10000;dialog.Top=-10000;dialog.ShowActivated=false;dialog.ShowInTaskbar=false;
            dialog.Show();Pump(120);dialog.UpdateLayout();
            var list=((System.Windows.Controls.DockPanel)dialog.Content).Children.OfType<System.Windows.Controls.ListBox>().Single();
            Assert.Equal(3,list.Items.Count,"Season preview");
            var group=((System.Windows.Controls.DockPanel)dialog.Content).Children.OfType<System.Windows.Controls.WrapPanel>()
                .SelectMany(el=>el.Children.OfType<System.Windows.Controls.StackPanel>())
                .SelectMany(el=>el.Children.OfType<System.Windows.Controls.ComboBox>()).First();
            Assert.Equal("All",group.Items[0].ToString());
            group.SelectedIndex=1;
            group.SelectedIndex=0;
            Assert.Equal(3,list.Items.Count,"All preview");
            Assert.True(((System.Windows.Controls.DockPanel)dialog.Content).Children.OfType<System.Windows.Controls.WrapPanel>()
                .SelectMany(el=>el.Children.OfType<System.Windows.Controls.Button>()).Any(b=>b.Content.ToString()=="Apply names"&&b.IsEnabled),"Valid targets");
            var manual=((System.Windows.Controls.DockPanel)dialog.Content).Children.OfType<System.Windows.Controls.WrapPanel>()
                .SelectMany(el=>el.Children.OfType<System.Windows.Controls.CheckBox>()).Single();
            manual.IsChecked=true;
            void ClickEpisode(int i){
                dialog.UpdateLayout();
                var row=(System.Windows.Controls.ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(i);
                row.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){
                    RoutedEvent=System.Windows.Input.Mouse.PreviewMouseDownEvent});
                dialog.UpdateLayout();
            }
            string Proposed(int i)=>((System.Windows.Controls.StackPanel)((System.Windows.Controls.Border)list.Items[i]).Child).Children
                .OfType<System.Windows.Controls.TextBlock>().Last().Text;
            ClickEpisode(2);ClickEpisode(0);
            Assert.True(Proposed(2).Contains("Episode 1.mkv")&&Proposed(0).Contains("Episode 2.mkv")&&!Proposed(1).Contains("→"),"Manual click order");
            ClickEpisode(2);Assert.True(Proposed(0).Contains("Episode 1.mkv"),"Deselect renumbers remaining picks");
            ClickEpisode(1);ClickEpisode(2);ClickEpisode(0);ClickEpisode(0);
            var bitmap=new RenderTargetBitmap((int)dialog.ActualWidth,(int)dialog.ActualHeight,96,96,PixelFormats.Pbgra32);
            bitmap.Render(dialog);
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using(var file=File.Create(Path.Combine(output,"rename.png")))encoder.Save(file);
            dialog.Close();
        }
        Assert.Equal(Color.FromRgb(255,84,116),Ui.Genesis.Brush("#65DFB2").Color,"New Genesis is always active");
        static IEnumerable<Button> Buttons(DependencyObject root)
        {
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
            {
                var child=VisualTreeHelper.GetChild(root,i);
                if(child is Button button)yield return button;
                else foreach(var nested in Buttons(child))yield return nested;
            }
        }
        Button Nav(string label)=>Buttons(hub).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)==label);
        void CheckMarker()
        {
            var button=Nav("Library");
            var layout=(Grid)((StackPanel)((Grid)button.Parent).Parent).Parent;
            var glass=(Border)layout.Children[0];
            Assert.True(glass.IsVisible&&!glass.IsHitTestVisible&&
                Math.Abs(button.TranslatePoint(new Point(),glass).Y)<2,"Glass selection follows the active page");
        }
        hub.Open("history");hub.Open("library");Shot("genesis-library");
        CheckMarker();
        Nav("Menu").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump(100);CheckMarker();
        Nav("Menu").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Pump(100);CheckMarker();
        w.Section("lang");hub.Open("home");Shot("genesis-ar");
        w.Width=780;hub.Open("library");Shot("genesis-small");w.Width=1100;
        w.Section("lang");w.Section("player");Shot("genesis-player");
        hub.Open("home");
        hub.Open("later");Shot("later22");
        hub.Episodes(path);Shot("details22");
        hub.Open("history");Shot("history22");
        hub.Open("sources");Shot("settings22");
        w.Section("player");Shot("player22");
        w.Section("player-settings basic-video");Shot("quality22");
        w.Section("player");
        // Exercise the actual layer reparenting offscreen without activating the display.
        w.UpdateLayout();
        var before=w.Shell.ActualWidth;
        Assert.Equal(before,w.Screen.ActualWidth,"Full width before opening overlays");
        if(fixtures!=null)
        {
            w.Play(new([Path.Combine(fixtures,"sample.mkv")]));
            for(int n=0;n<70&&w.Seek.Value<=0;n++)Pump(75);
            Assert.True(w.VideoActive&&w.Seek.Maximum>1&&w.Seek.Value>0,"Real video plays");
            TestFfmpeg.Load();
            w.Section("player-settings tracks");
            Pump(650);Shot("subtitle-menu");
            var combo=w.Pane.Children.OfType<System.Windows.Controls.ComboBox>().ElementAt(1);
            Assert.True(!combo.Items.Cast<string>().Any(i=>i.Contains("0:00:15")),"Plain subtitle menu");
            combo.SelectedIndex=1;Pump(450);
            w.Section("player-settings sync");Pump(450);Shot("live-sync");
            var lines=w.Pane.Children.OfType<System.Windows.Controls.ListBox>().Single();
            var item=(System.Windows.Controls.ListBoxItem)lines.ItemContainerGenerator.ContainerFromIndex(0);
            item.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){
                RoutedEvent=System.Windows.Input.Mouse.PreviewMouseDownEvent});
            Assert.Equal(0,lines.SelectedIndex,"Click aligned the first line");
            Pump(350);
            Assert.True(new TrackStore(LocalFiles.Root).Load(Path.Combine(fixtures,"sample.mkv")).Options.ContainsKey("sub-delay"),"Mouse alignment saved");
            lines.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                PresentationSource.FromVisual(w),0,System.Windows.Input.Key.Enter){RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent});
            Pump(400);Shot("aligned");
            var stored=new TrackStore(LocalFiles.Root).Load(Path.Combine(fixtures,"sample.mkv"));
            Assert.True(stored.Options.TryGetValue("sub-delay",out var saved)&&double.Parse(saved,System.Globalization.CultureInfo.InvariantCulture)>0,"Alignment saved");
            w.Section("player");
        }
        else {w.Host.Visibility=Visibility.Visible;w.Landing.Visibility=Visibility.Collapsed;}
        var startTime=w.Seek.Value;
        for(int cycle=0;cycle<2;cycle++)
        {
            w.FloatChrome(true);Pump(85);
            var surface=w.Host.Child!.Controls[0];
            var frame=surface.RectangleToScreen(surface.ClientRectangle);
            w.Section("player-settings tracks");Pump(85);
            var layers=w.Shell.Children.OfType<GlassLayer>().ToArray();
            Assert.Equal(3,layers.Length);
            foreach(var layer in layers)
            {
                // Never place visible test controls on the user's desktop.
                layer.Child.Opacity=0;layer.Child.IsHitTestVisible=false;
                layer.Show(true);
                layer.Child.UpdateLayout();
                Assert.True(layer.Child.RenderSize.Width>0 && layer.Child.RenderSize.Height>0,"Layer has content");
            }
            Assert.Equal(before,w.Host.ActualWidth,"Native host width");
            Assert.Equal(w.Shell.ActualHeight,w.Host.ActualHeight,"Native host height");
            Assert.True(w.Screen.ActualWidth==before&&w.Screen.ActualHeight==w.Shell.ActualHeight,"Tracks must not resize video");
            w.Section("player-settings image");Pump(85);
            Assert.True(w.Screen.ActualWidth==before&&w.Screen.ActualHeight==w.Shell.ActualHeight,"Quality must not resize video");
            Assert.Equal(frame,surface.RectangleToScreen(surface.ClientRectangle),"MPV surface unchanged during menu navigation");
            foreach(var layer in layers){layer.Show(false);layer.Child.Opacity=1;layer.Child.IsHitTestVisible=true;}
            w.Section("player");w.FloatChrome(false);Pump(85);
            Assert.True(!w.Shell.Children.OfType<GlassLayer>().Any(),"Overlay cleanup");
            Assert.True(w.Shell.Children.IndexOf(w.Transport)<w.Shell.Children.IndexOf(hub),"Library above restored controls");
            Assert.True(w.TopBar.Parent==w.Shell&&w.Transport.Parent==w.Shell&&w.Screen.ActualWidth==before,"Controls restored");
        }
        if(fixtures!=null)
        {
            Pump(350);
            Assert.True(w.Seek.Value>startTime,"Playback progressed while switching layers");
            w.Navigate("home");
            for(int n=0;n<80&&w.VideoActive;n++)Pump(50);
            Assert.True(!w.VideoActive,"Released MPV on return");
        }
        else {w.Host.Visibility=Visibility.Collapsed;w.Landing.Visibility=Visibility.Visible;}
        w.Section("lang");w.Width=790;w.Height=600;
        hub.Open("home");Shot("home22-ar");
        hub.Open("library");hub.Episodes(path);Shot("details22-ar");
        w.Close();Pump(400);app.Shutdown();
    }
}
