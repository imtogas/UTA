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
        bool updating;
        DateTime nextPoll;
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
                bool announce=offer!=null&&Offer!=offer;
                Offer=offer;
                ReleaseStatus=offer==null?L("أنت على أحدث إصدار.","Up to date."):$"UTA {offer.Version}";
                if(!manual&&UpdatesEnabled&&announce&&IsActive&&!LibrarySuspended&&!ending&&!Library.GameMode.Busy)
                    WorkspaceDialog.Show(this,ReleaseStatus+L(" متاح في الإعدادات ← عام."," is available in Settings → General."),prefs.Arabic,false);
                nextPoll=DateTime.UtcNow.AddDays(1);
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
        internal async Task InstallRelease()
        {
            if(!CanUpdate||updating||ending||Offer is not {} offer)return;
            string blocked=L("احفظ الإعادة واخرج من محرك التصوير وأوقف المشاهدة ثم أعد المحاولة.","Save replay, exit Capture and stop playback before updating.");
            if(CaptureRunning()||LibrarySuspended){WorkspaceDialog.Show(this,blocked,prefs.Arabic,false);return;}
            if(!WorkspaceDialog.Show(this,L("تحميل التحديث وإغلاق UTA لفتح المثبّت؟","Download the update and close UTA to open Setup?"),prefs.Arabic))return;
            updating=true;
            string? file=null;
            bool started=false;
            try
            {
                ReleaseStatus=L("جارٍ التحميل والتحقق…","Downloading and verifying…");ReleaseChanged?.Invoke();
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(updateStop.Token);
                timeout.CancelAfter(TimeSpan.FromMinutes(20));
                Directory.CreateDirectory(UpdateFolder);
                file=Path.Combine(UpdateFolder,$"UTA-{offer.Version}-{Guid.NewGuid():N}.exe");
                await using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true))
                    await ReleaseFeed.Download(offer,stream,timeout.Token);
                if(ending||LibrarySuspended||CaptureRunning()||changingTray||dismissing)
                {ReleaseStatus=blocked;return;}
                if(!IsActive&&!WorkspaceDialog.Show(this,L("اكتمل التحقق. هل تريد إغلاق UTA وفتح المثبّت؟","Verified. Close UTA and open Setup?"),prefs.Arabic))
                {ReleaseStatus=offer.Version.ToString();return;}
                if(ending||LibrarySuspended||CaptureRunning()){ReleaseStatus=blocked;return;}
                var info=FileVersionInfo.GetVersionInfo(file);
                if(info.ProductVersion?.Trim()!=offer.Version.ToString()||info.ProductName?.Trim()!="UTA")throw new InvalidDataException();
                using var installer=Process.Start(new ProcessStartInfo(file){UseShellExecute=false,WorkingDirectory=UpdateFolder});
                if(installer==null)throw new IOException();
                started=true;
                CloseWorkspaceOnly();
            }
            catch(Exception){ReleaseStatus=L("فشل تحميل التحديث أو التحقق منه. بقي الإصدار الحالي دون تغيير.","Download or verification failed. Current version unchanged.");}
            finally
            {
                if(!started&&file!=null)try{File.Delete(file);}catch(IOException){}catch(UnauthorizedAccessException){}
                updating=false;if(!ending)ReleaseChanged?.Invoke();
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
            Say(L("تحديثات UTA","UTA updates"),16,"#F2F3F5");
            Toggle(L("فحص التحديثات تلقائيًا","Automatically check for updates"),Owner.UpdatesEnabled,b=>Owner.UpdatesEnabled=b);
            Say(L("يفحص UTA إصدارات GitHub العامة بدون حساب. يبدأ التنزيل والتثبيت بموافقتك فقط.",
                "UTA checks public GitHub releases without signing in. You choose when to download and install."));
            var check=Btn(L("فحص الآن","Check now"),()=>_=Owner.CheckRelease(true));
            var forget=Btn(L("حذف الرمز القديم من الجهاز","Remove old token from this PC"),()=>{
                try{Owner.ForgetLegacyKey();Render();}
                catch(Exception e) when(e is IOException or UnauthorizedAccessException){Player.WorkspaceDialog.Show(Owner,e.Message,arabic(),false);}
            });
            forget.Visibility=Owner.HasLegacyKey?Visibility.Visible:Visibility.Collapsed;
            var install=Btn(L("تحديث","Update"),()=>_=Owner.InstallRelease(),true);
            var message=T("",14,mint);
            var notes=T("",14,"#C9CDD4");
            var details=new ScrollViewer{Content=notes,MaxHeight=190,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            void Refresh()
            {
                message.Text=Owner.ReleaseStatus;
                notes.Text=Owner.Offer?.Notes??"";
                details.Visibility=notes.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
                install.Visibility=Owner.Offer==null?Visibility.Collapsed:Visibility.Visible;
            }
            message.Loaded+=(_,_)=>{Owner.ReleaseChanged+=Refresh;Refresh();};
            message.Unloaded+=(_,_)=>Owner.ReleaseChanged-=Refresh;
            Row(check,forget);body.Children.Add(message);body.Children.Add(details);Row(install);
        }
    }
}
