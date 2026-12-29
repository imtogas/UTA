using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace UTA.Player
{
    public partial class PlayerWindow
    {
        internal bool CanUpdate=>AppInfo.IsRelease&&!AppInfo.IsPortable&&!check&&File.Exists(Path.Combine(AppContext.BaseDirectory,"UTA.release"));
        string UpdateFolder=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"UTA Updates");
        internal bool HasLegacyKey=>File.Exists(Path.Combine(UpdateFolder,"github.bin"));
        internal void ForgetLegacyKey()=>File.Delete(Path.Combine(UpdateFolder,"github.bin"));
        internal bool UpdatesEnabled
        {
            get=>prefs.CheckForUpdates;
            set
            {
                bool prior=prefs.CheckForUpdates;
                prefs.CheckForUpdates=value;
                try{LocalFiles.Write(Preferences,prefs);}
                catch{prefs.CheckForUpdates=prior;throw;}
                if(value)_=CheckRelease(true);
            }
        }
        internal string ReleaseStatus {get;private set;}="";
        internal event Action? ReleaseChanged;
        readonly CancellationTokenSource updateStop=new();
        bool updating,pendingAnnouncement;
        DateTime nextPoll;
        internal bool Updating=>updating;
        internal long Received {get;private set;}=-1;
        internal bool Deferred=>Offer!=null && prefs.DeferredVersion==Offer.Version.ToString() && prefs.UpdateReminderUtc>DateTime.UtcNow;
        internal string ReminderTime=>prefs.UpdateReminderUtc.ToLocalTime().ToString("g");
        internal void DeferUpdate()
        {
            if(updating||Offer==null)return;
            var prior=(prefs.DeferredVersion,prefs.UpdateReminderUtc);
            prefs.DeferredVersion=Offer.Version.ToString();
            prefs.UpdateReminderUtc=DateTime.UtcNow.AddDays(1);
            try{if(!check)LocalFiles.Write(Preferences,prefs);}
            catch{(prefs.DeferredVersion,prefs.UpdateReminderUtc)=prior;throw;}
            pendingAnnouncement=false;
            nextPoll=prefs.UpdateReminderUtc;
            ReleaseChanged?.Invoke();
            hub?.Notify(L("تم تأجيل التذكير لمدة 24 ساعة","Reminder postponed for 24 hours"));
        }

        int transfer;
        Action<long> BeginTransfer()
        {
            int generation=++transfer;
            Received=0;
            ReleaseStatus=L("جارٍ التنزيل والتحقق…","Downloading and verifying…");
            ReleaseChanged?.Invoke();
            return bytes=>Post(()=>{
                if(generation!=transfer||ending||!updating)return;
                Received=bytes;
                ReleaseChanged?.Invoke();
            });
        }

        void FinishTransfer()
        {
            ++transfer;
            updating=false;
            Received=-1;
            if(!ending)ReleaseChanged?.Invoke();
        }

#if !UTA_RELEASE
        // No network, real installer path or executable payload in the Dev demonstration.
        sealed class SampleStream(byte[] data):MemoryStream(data,false)
        {
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken stop=default)
            {
                await Task.Delay(80,stop).ConfigureAwait(false);
                return await base.ReadAsync(buffer,stop).ConfigureAwait(false);
            }
        }
        internal void PreviewUpdate()
        {
            if(updating||ending)return;
            Offer=new(new Version(2,0,1),0,4096000,"","");
            ReleaseStatus="";
            ReleaseChanged?.Invoke();
        }
        internal async Task PreviewDownload()
        {
            if(updating||ending||Offer is not {Asset:0} demo)return;
            updating=true;
            try
            {
                var data=new byte[demo.Bytes];
                var digest=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data));
                using var sample=new SampleStream(data);
                await ReleaseFeed.CopyVerified(demo with{Digest=digest},sample,Stream.Null,updateStop.Token,BeginTransfer());
                ReleaseStatus=L("اكتملت المحاكاة والتحقق. لم يتم تثبيت شيء.","Preview verified. Nothing was installed.");
                if(hub?.ReviewingUpdate==false)hub.Notify(ReleaseStatus);
            }
            catch(OperationCanceledException){}
            catch(Exception ex){ReleaseStatus=ex.Message;}
            finally{FinishTransfer();}
        }
#endif
        internal ReleaseOffer? Offer {get;private set;}

        void SetupReleaseUpdates()
        {
            var poll=new DispatcherTimer{Interval=TimeSpan.FromSeconds(30)};
            poll.Tick+=(_,_)=>{
                poll.Interval=TimeSpan.FromMinutes(10);
                if(UpdatesEnabled&&DateTime.UtcNow>=nextPoll&&!LibrarySuspended&&IsActive&&!Library.GameMode.Busy)
                    _=CheckRelease(false);
            };
            Closed+=(_,_)=>{poll.Stop();updateStop.Cancel();};
            poll.Start();
        }
        internal async Task CheckRelease(bool manual)
        {
            if(!CanUpdate||(!manual&&!UpdatesEnabled)||ending||updating)return;
            updating=true;
            nextPoll=DateTime.UtcNow.AddHours(6);
            try
            {
                ReleaseStatus=L("جارٍ فحص التحديثات…","Checking for updates…");ReleaseChanged?.Invoke();
                var offer=await ReleaseFeed.Latest(updateStop.Token);
                bool announce=offer!=null&&(Offer!=offer||pendingAnnouncement||prefs.DeferredVersion==offer.Version.ToString() && prefs.UpdateReminderUtc<=DateTime.UtcNow);
                Offer=offer;
                ReleaseStatus=offer==null?L("أنت على أحدث إصدار.","Up to date."):$"UTA {offer.Version}";
                nextPoll=Deferred?prefs.UpdateReminderUtc:DateTime.UtcNow.AddDays(1);
                if(!manual&&UpdatesEnabled&&announce&&!Deferred&&!ending)
                {
                    if(IsActive&&!LibrarySuspended&&!Library.GameMode.Busy && hub?.IsVisible==true)
                    {
                        hub.Notify(ReleaseStatus+L(" متاح الآن"," is available"),review:hub.ReviewUpdate);
                        pendingAnnouncement=false;
                        prefs.DeferredVersion="";
                    }
                    else {nextPoll=DateTime.UtcNow.AddMinutes(10);pendingAnnouncement=true;}
                }
            }
            catch(Exception)
            {
                Offer=null;
                ReleaseStatus=L("تعذّر الوصول لإصدارات UTA على GitHub. تحقق من الاتصال وجرّب لاحقًا.","Could not reach UTA releases on GitHub. Check your connection and try again later.");
            }
            finally{updating=false;if(!ending)ReleaseChanged?.Invoke();}
        }

        bool CaptureRunning()
        {
            if(!Mutex.TryOpenExisting(AppInfo.EngineMutex,out var lease))return false;
            lease.Dispose();return true;
        }
        internal static async Task<bool> StopForUpdate(Func<bool> running,Func<Task<string?>> exit,CancellationToken stop,int polls=300)
        {
            if(!running())return true;
            // The normal exit command lets the engine finish pending saves. Never kill it.
            if(await exit() is not {Length:>0})return !running();
            for(int i=0;i<polls&&running();i++)await Task.Delay(200,stop);
            return !running();
        }

        internal static ProcessStartInfo SetupCommand(string file)=>new(file){
            UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(file)!,
            ArgumentList={"/SILENT","/NORESTART","/UTAUpdate=1","/DIR="+Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory)}
        };

        internal async Task InstallRelease()
        {
            if(!CanUpdate||updating||ending||Offer is not {} offer)return;
            updating=true;
            string? file=null;
            bool started=false;
            try
            {
                var progress=BeginTransfer();
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(updateStop.Token);
                timeout.CancelAfter(TimeSpan.FromMinutes(20));
                Directory.CreateDirectory(UpdateFolder);
                file=Path.Combine(UpdateFolder,$"UTA-{offer.Version}-{Guid.NewGuid():N}.exe");
                await using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true))
                    await ReleaseFeed.Download(offer,stream,timeout.Token,progress);
                if(ending||SystemShutdown)return;
                var info=FileVersionInfo.GetVersionInfo(file);
                if(info.ProductVersion?.Trim()!=offer.Version.ToString()||info.ProductName?.Trim()!="UTA")throw new InvalidDataException();
                // Keep the verified payload read-locked across the asynchronous engine shutdown.
                using var payload=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read);
                var hash=await System.Security.Cryptography.SHA256.HashDataAsync(payload,updateStop.Token);
                if(!Convert.ToHexString(hash).Equals(offer.Digest,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                if(ending||SystemShutdown||changingTray||dismissing||exitingCapture)
                {ReleaseStatus=L("أعد المحاولة بعد إغلاق النافذة الحالية.","Please retry after the current transition.");return;}
                if(!await StopForUpdate(CaptureRunning,()=>UTA.App.PipeClient.SendAsync("exit",3000),updateStop.Token))
                {
                    ReleaseStatus=L("لم يكتمل إغلاق التصوير. لم يبدأ التثبيت، حاول لاحقًا.","Capture has not finished closing. Setup did not start. Try again later.");
                    return;
                }
                if(ending||SystemShutdown)return;
                using var installer=Process.Start(SetupCommand(file));
                if(installer==null)throw new IOException();
                started=true;
                CloseWorkspaceOnly();
            }
            catch(Exception){ReleaseStatus=L("فشل تحميل التحديث أو التحقق منه. بقي الإصدار الحالي دون تغيير.","Download or verification failed. Current version unchanged.");}
            finally
            {
                if(!started&&file!=null)try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}
                FinishTransfer();
            }
        }
    }
}
namespace UTA.Library
{
    internal sealed partial class Hub
    {
        void UpdateSettings()
        {
            var panel=new StackPanel();
            var card=Ui.Glass.Group(panel);
            body.Children.Add(card);
            var heading=new DockPanel();
            var version=T("v"+AppInfo.Version,13,mint,true);
            version.FlowDirection=FlowDirection.LeftToRight;
            DockPanel.SetDock(version,Dock.Right);
            heading.Children.Add(version);
            heading.Children.Add(T(L("تحديثات UTA","UTA updates"),19,"#F2F5F8",true));
            panel.Children.Add(heading);
            var tools=new WrapPanel();
#if UTA_RELEASE
            Toggle(L("فحص التحديثات تلقائيًا","Automatically check for updates"),Owner.UpdatesEnabled,b=>Owner.UpdatesEnabled=b,panel);
            panel.Children.Add(T(L("عند التثبيت يُغلق التصوير ويُعاد تشغيل UTA تلقائيًا. ستفقد الإعادة غير المحفوظة.",
                "Installing closes Capture and restarts UTA automatically. Unsaved replay will be lost."),14,muted));
            var check=Btn(L("فحص الآن","Check now"),()=>_=Owner.CheckRelease(true));
            if(Owner.HasLegacyKey)tools.Children.Add(Btn(L("حذف الرمز القديم من الجهاز","Remove old token from this PC"),()=>{
                try{Owner.ForgetLegacyKey();Render();}catch(Exception ex){Notify(ex.Message,true);}
            }));
            var install=Btn(L("تنزيل وتثبيت","Download and install"),()=>_=Owner.InstallRelease(),true);
#else
            panel.Children.Add(T(L("محاكاة محلية فقط. لن يتصل البرنامج بالإنترنت أو يثبّت تحديثًا.",
                "Local simulation only. No network request or installation."),14,muted));
            var check=Btn(L("معاينة التحديث","Preview update"),()=>{Owner.PreviewUpdate();RestoreScroll(double.PositiveInfinity);},true);
            var install=Btn(L("تجربة التنزيل","Simulate download"),()=>_=Owner.PreviewDownload(),true);
#endif
            var later=Btn(L("ذكّرني غدًا","Remind me tomorrow"),Owner.DeferUpdate);
            var summary=T("",16,"#F2F5F8",true);
            var notes=new StackPanel();
            var details=new ScrollViewer{Content=notes,MaxHeight=185,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            var message=T("",14,mint);
            var progress=new ProgressBar{Minimum=0,Maximum=100,Height=6,Margin=new(8,6,8,8),Foreground=B(mint),Background=B("#33414B"),BorderThickness=new(0)};
            var reminder=T("",13,muted);
            Player.ReleaseOffer? rendered=null;
            void Refresh()
            {
                var offer=Owner.Offer;
                bool downloading=Owner.Received>=0 && offer!=null;
                check.IsEnabled=install.IsEnabled=later.IsEnabled=!Owner.Updating;
                tools.Visibility=downloading?Visibility.Collapsed:Visibility.Visible;
                install.Visibility=summary.Visibility=offer==null?Visibility.Collapsed:Visibility.Visible;
                later.Visibility=offer!=null&&!Owner.Deferred?Visibility.Visible:Visibility.Collapsed;
                reminder.Visibility=Owner.Deferred&&!downloading?Visibility.Visible:Visibility.Collapsed;
                reminder.Text=Owner.Deferred?L("موعد التذكير التالي  ","Next reminder  ")+Owner.ReminderTime:"";
                if(rendered!=offer)
                {
                    rendered=offer;
                    notes.Children.Clear();
                    if(offer!=null)
                    {
                        summary.Text=$"UTA {offer.Version}   ·   {offer.Bytes/1048576d:0.0} MiB";
                        string text=offer.Notes;
#if !UTA_RELEASE
                        text=L(
                "- مؤشرات الصوت والتقديم والترجيع أثناء المشاهدة.\n- تذكّر المسارات في الحلقات التالية.\n- جلب الأغلفة الناقصة وبطاقات متابعة أوضح.",
                "- Volume and seek feedback during playback.\n- Remember track choices across episodes.\n- Fetch missing posters and see remaining time on resume cards.");
#endif
                        foreach(string raw in text.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).Take(60))
                        {
                            bool bullet=raw.StartsWith("- ")||raw.StartsWith("* ");
                            var line=raw.TrimStart('#').Trim().Replace("**","");
                            if(line.Length==0)continue;
                            bullet=bullet && line.Length>2;
                            notes.Children.Add(T(bullet?"•  "+line[2..]:line,14,raw.StartsWith('#')?mint:"#D4DDE5",raw.StartsWith('#')));
                        }
                        details.ScrollToTop();
                    }
                }
                details.Visibility=notes.Children.Count>0?Visibility.Visible:Visibility.Collapsed;
                progress.Visibility=downloading?Visibility.Visible:Visibility.Collapsed;
                message.Text=downloading?L("جارٍ التنزيل والتحقق…","Downloading and verifying…"):Owner.ReleaseStatus;
                if(downloading)
                {
                    progress.Value=100d*Owner.Received/offer!.Bytes;
                    message.Text+=$"   {progress.Value:0}%   ·   {Owner.Received/1048576d:0.0} / {offer.Bytes/1048576d:0.0} MiB";
                }
                message.Visibility=message.Text==""||message.Text==($"UTA {offer?.Version}")?Visibility.Collapsed:Visibility.Visible;
#if !UTA_RELEASE
                check.Visibility=offer==null?Visibility.Visible:Visibility.Collapsed;
#endif
            }
            card.Loaded+=(_,_)=>{Owner.ReleaseChanged+=Refresh;Refresh();};
            card.Unloaded+=(_,_)=>Owner.ReleaseChanged-=Refresh;
            tools.Children.Add(install);tools.Children.Add(later);tools.Children.Add(check);
            panel.Children.Add(summary);panel.Children.Add(details);panel.Children.Add(message);
            panel.Children.Add(progress);panel.Children.Add(reminder);panel.Children.Add(tools);
            Refresh();
        }
    }
}
