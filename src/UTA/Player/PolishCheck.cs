#if PLAYER_CHECK
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using UTA.Library;

namespace UTA.Library
{
    internal sealed partial class Hub
    {
        internal async Task CheckLocalArt(string file,Action<bool,string> pass)
        {
            var path=Path.Combine(Path.GetDirectoryName(file)!,"test-art.png");
            using(var source=Application.GetResourceStream(new Uri("pack://application:,,,/UTA;component/Assets/Branding/UTA-Genesis.png"))!.Stream)
            using(var output=File.Create(path))source.CopyTo(output);
            var bitmap=await Task.Run(()=>DecodeArt(path,128));
            pass(bitmap is {IsFrozen:true,PixelWidth:128},"background poster decode");
            pass(await Task.Run(()=>DecodeArt(file,128))==null,"invalid artwork fallback");
            var sample=new MatchOption("Kitsu",1,"Official","1998","Original",["Star Road"]);
            pass(Metadata.MatchesTitle(sample,MediaName.Normalize("Star.Road"),1998)
                && !Metadata.MatchesTitle(sample,MediaName.Normalize("Star Road"),2021)
                && !Metadata.MatchesTitle(sample,"star",1998),"alternate title respects year and exact normalized name");
        }
        internal void CheckMenus(string file,Action<bool,string> pass)
        {
            var dir=Path.GetDirectoryName(file)!;
            db.Put("main",new Options{Roots=[new Root(dir,"anime","Fixture")]});
            var media=new Asset(file,dir,"anime",File.GetLastWriteTimeUtc(file).Ticks,new FileInfo(file).Length,
                DateTime.UtcNow,MediaName.Parse(file,"anime"));
            db.Put(file,media);
            viewing.Log(file,4,15,false);
            Open("library");
            var title=shows.Values.Single();
            pass(InContinue(title),"title in Continue Watching");
            var quick=TitleMenu(title,true);
            pass(quick.Items.OfType<MenuItem>().Count()==4,"compact resume menu with separate progress reset");
            var grid=new Grid();
            var more=AttachTitleMenu(grid,title);
            pass(grid.ContextMenu?.Items.OfType<MenuItem>().Any()==true&&more.Content.ToString()=="⋯","shared right-click and options menu");
            grid.ContextMenu!.Items.OfType<MenuItem>().Single(i=>i.Header?.ToString()==L("إزالة من أكمل المشاهدة","Remove from Continue Watching"))
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Open("home");Open("library");Open("continue");
            using(var reopened=new Catalog(dir))
                pass(reopened.Get<Viewed>(file)?.ContinueHidden==true,"continue visibility is stored in catalog");
            pass(!InContinue(title)&&db.Get<Viewed>(file) is {Seconds:4,ContinueHidden:true}&&db.Get<WatchEvent>(file)?.Seconds==4,
                "removal survives reload and preserves history and progress");
            viewing.Log(file,6,15,false);Reload();
            pass(InContinue(title),"watching a removed title brings it back");
            Open("sources");
            pass(settingsRail.Children.Count==7&&settingsNav.Visibility==Visibility.Visible,"all settings categories in fixed rail");
            settingsGroup=4;playerSettingsTab=1;Render();
            pass(body.Children.OfType<StackPanel>().Any(p=>p.Children.OfType<Border>().Any(b=>b.Child is Grid row && row.Children.OfType<ComboBox>().Any())),"picture controls are hosted in Settings");
            settingsGroup=0;
            Go("anime");ShowTitle(title[0].Show);
        }
    }
}
namespace UTA.Player
{
    public partial class PlayerWindow
    {
        async void CheckPolish()
        {
            var fixture=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","qa","player"));
            var log=Path.Combine(fixture,"polish.log");
            File.WriteAllText(log,"START\n");
            void Pass(bool value,string name)
            {
                File.AppendAllText(log,(value?"PASS ":"FAIL ")+name+"\n");
                if(!value)failures.Add(name);
            }
            async Task Until(string name,Func<bool> works)
            {
                for(int i=0;i<70&&!works();i++)await Task.Delay(90);
                if(!works())throw new InvalidOperationException(name);
                Pass(true,name);
            }
            void KeyPress(Key key)
            {
                var e=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(this),1,key)
                    {RoutedEvent=Keyboard.PreviewKeyDownEvent};
                Keys(this,e);
                e.RoutedEvent=Keyboard.PreviewKeyUpEvent;
                KeyReleased(this,e);
            }
            try
            {
                string file=Path.Combine(folder,"Polish Fixture - 01.mkv");
                File.Copy(Path.Combine(fixture,"chapters.mkv"),file,true);
                File.Copy(Path.Combine(fixture,"chapters.mkv"),Path.Combine(folder,"Polish Fixture - 02.mkv"),true);
                var hub=EnsureHub();
                await hub.CheckLocalArt(file,Pass);
                hub.CheckMenus(file,Pass);
                var work=hub.Snapshot();
                Browse(false);Pass(hub.Snapshot().Tab=="anime"&&hub.Snapshot().Detail=="","mouse back to anime list");
                Browse(true);Pass(hub.Snapshot().Detail==work.Detail&&work.Detail!="","mouse forward to work");
                prefs.CloseToTray=true;prefs.PosterWidth=180;prefs.StartupPage="library";
                LocalFiles.Write(Preferences,prefs);
                Pass(LocalFiles.Read<PlayerPrefs>(Preferences) is {CloseToTray:true,PosterWidth:180,StartupPage:"library"},"workspace settings roundtrip");
                Play(new([file]));
                await Until("video resumes from library",()=>state?.Path==file&&state.Time>=5);
                UpdateLayout();
                var frame=surface.RectangleToScreen(surface.ClientRectangle);
                UpdateChrome(false,false,Environment.TickCount64);
                UpdateLayout();
                Pass(surface.RectangleToScreen(surface.ClientRectangle)==frame,"video stays fixed when bars hide");
                Pass(!TopBar.IsVisible&&!Transport.IsVisible,"off-window hides controls");
                UpdateChrome(true,true,Environment.TickCount64);
                UpdateLayout();
                Pass(surface.RectangleToScreen(surface.ClientRectangle)==frame,"video stays fixed when bars return");
                Pass(TopBar.IsVisible&&Transport.IsVisible,"pointer return restores controls");
                Browse(false);
                await Until("back from video releases player",()=>hub.IsVisible&&engine==null&&hub.Snapshot().Detail==work.Detail);
                Browse(true);
                await Until("forward restores playing file",()=>state?.Path==file&&state.Time>=5&&!state.Paused);
                Shell.Focus();
                KeyPress(Key.Space);
                await Until("Space pauses",()=>state?.Paused==true);
                var pausedAt=state!.Time;
                var thumb=await Task.Run(()=>PreviewFrame(file,3));
                Pass(thumb is {IsFrozen:true,PixelWidth:192}&&state.Paused&&Math.Abs(state.Time-pausedAt)<.1,"hover preview without seeking");
                Full();KeyPress(Key.Escape);
                Pass(!full,"Escape exits fullscreen");
                var original=RestoreBounds;
                WindowState=WindowState.Maximized;
                Full();
                UpdateLayout();
                var bounds=System.Windows.Forms.Screen.FromHandle(surface.Handle).Bounds;
                Pass(surface.RectangleToScreen(surface.ClientRectangle)==bounds,"maximized to fullscreen fills monitor");
                Full();
                Pass(WindowState==WindowState.Maximized,"returns to maximized");
                WindowState=WindowState.Normal;
                UpdateLayout();
                Pass(RestoreBounds==original,"restore original normal bounds");
                var before=state!.Time;
                KeyPress(Key.Left);
                await Until("left arrow seeks",()=>state?.Time<before-1.0);
                JumpTo(SeekAt(Seek.ActualWidth*.70));
                await Until("seek bar mapping",()=>state?.Time>8);
                MoveToTray();
                await Until("tray releases playback",()=>inTray&&engine==null&&!VideoActive);
                ShowFromTray();
                Pass(!inTray&&IsVisible&&engine==null,"restore workspace without starting playback");
                var second=Path.Combine(folder,"Polish Fixture - 02.mkv");
                prefs.Resume=false;
                prefs.Next=true;
                Play(new([file,second]));
                await Until("named intro offers skip",()=>state?.Path==file&&SkipPart.IsVisible);
                SkipPart.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until("skip reaches credits and offers countdown",()=>state?.Chapter==1&&CancelFollowing.IsVisible);
                CancelFollowing.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                JumpTo(state!.Duration-.8);
                await Until("cancel holds current file without changing preference",()=>state?.Path==file&&state.Paused&&prefs.Next);
                Step(1);
                await Until("next file resets cancellation",()=>state?.Path==second&&!cancelNext);
                Pass(ChapterKind([new Track(0,"","Opening scene")],0)==0,"ambiguous chapter ignored");
                Pass(ChapterKind([new Track(0,"","شارة البداية")],0)==1,"Arabic intro recognized");
                using var process=System.Diagnostics.Process.GetCurrentProcess();
                for(int cycle=1;cycle<=3;cycle++)
                {
                    if(cycle>1)
                    {
                        Play(new([second]));
                        await Until($"cycle {cycle} playback",()=>state?.Path==second&&state.Time>.3);
                    }
                    var worker=engine!.Worker!;
                    Navigate("home");
                    await Until($"cycle {cycle} player stopped",()=>worker.IsCompleted&&engine==null&&!VideoActive&&hub.IsVisible);
                    await Task.Delay(350);
                    process.Refresh();
                    File.AppendAllText(log,$"cycle={cycle} workingMiB={process.WorkingSet64/1048576} privateMiB={process.PrivateMemorySize64/1048576} handles={process.HandleCount}\n");
                }
            }
            catch(Exception ex){failures.Add(ex.ToString());}
            finally
            {
                foreach(var fail in failures)File.AppendAllText(log,"ERROR "+fail+"\n");
                File.AppendAllText(log,"DONE "+failures.Count+"\n");
                CloseWorkspaceOnly();
            }
        }
    }
}
#endif
