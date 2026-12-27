using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace UTA.Player;

internal sealed class HoldSpeedState
{
    public bool Active {get;private set;}
    public double PreviousSpeed {get;private set;}=1;
    // WinForms sends MouseClick before MouseUp. Only a new press starts a new gesture.
    public bool MousePressConsumed {get;private set;}
    public void NewMousePress()=>MousePressConsumed=false;
    public (bool Activated,double TargetSpeed) Begin(double currentSpeed,bool fromMouse=false)
    {
        if(Active)return (false,currentSpeed);
        PreviousSpeed=currentSpeed>0?currentSpeed:1;
        Active=true;
        if(fromMouse)MousePressConsumed=true;
        return (true,Math.Max(2.0,PreviousSpeed));
    }
    public (bool Restored,double Speed) End()
    {
        if(!Active)return (false,PreviousSpeed);
        Active=false;
        return (true,PreviousSpeed);
    }
}

public partial class PlayerWindow
{
    readonly HoldSpeedState holdSpeed=new();
    readonly DispatcherTimer holdTimer=new(){Interval=TimeSpan.FromMilliseconds(320)};
    bool holdMouseArmed,holdSpaceArmed;
    Action? noticeActionHandler;

    internal void SetPreviewNoticeForTest(string message,string? actionLabel=null)=>Note(message,60000,actionLabel,()=>{});

    void ConfigureQuickPlayback()
    {
        holdTimer.Tick+=(_,_)=>{
            holdTimer.Stop();
            if((holdMouseArmed||holdSpaceArmed)&&VideoActive&&!ending&&state?.Path is {Length:>0}&&state?.Paused!=true)
                ActivateHoldSpeed();
        };
    }

    void ArmMouseHold()
    {
        if(holdSpaceArmed||mini||!VideoActive||state?.Path is not {Length:>0}||state?.Paused==true)return;
        holdMouseArmed=true;
        holdTimer.Stop();
        holdTimer.Start();
    }

    void ReleaseMouseHold()
    {
        if(holdMouseArmed)EndHoldSpeed();
    }

    void HandleSpaceDown(bool isRepeat)
    {
        if(isRepeat||holdMouseArmed||holdSpaceArmed)return;
        if(!VideoActive||state?.Path is not {Length:>0}||state?.Paused==true)
        {
            Toggle();
            return;
        }
        holdSpaceArmed=true;
        holdTimer.Stop();
        holdTimer.Start();
    }

    void HandleSpaceUp()
    {
        bool tap=!holdSpeed.Active;
        EndHoldSpeed();
        if(tap)Toggle();
    }

    void ActivateHoldSpeed()
    {
        var (activated,target)=holdSpeed.Begin(state?.Speed??prefs.PlaybackSpeed,holdMouseArmed);
        if(!activated)return;
        engine?.Set("speed",Mpv.F(target));
        Feedback(Mpv.F(target)+"×  "+L("تسريع مؤقت","Hold speed"),"gauge",hold:true);
    }

    void EndHoldSpeed()
    {
        holdTimer.Stop();
        holdMouseArmed=false;
        holdSpaceArmed=false;
        var (restored,prev)=holdSpeed.End();
        if(!restored)return;
        engine?.Set("speed",Mpv.F(prev));
        if(holdingHud)HideHud();
    }

    void InvokeNoticeAction(object sender,RoutedEventArgs e)
    {
        var run=noticeActionHandler;
        noticeActionHandler=null;
        NoticeAction.Visibility=Visibility.Collapsed;
        Notice.Visibility=Visibility.Collapsed;
        try{run?.Invoke();}
        catch(Exception ex){Error(ex.Message);}
    }

    async void TakeScreenshot()
    {
        if(engine==null||state?.Path is not {Length:>0})return;
        string dir=Path.Combine(folder,"Screenshots");
        Directory.CreateDirectory(dir);
        string file=Path.Combine(dir,$"UTA-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png");
        engine.Cmd("screenshot-to-file",file,"subtitles");
        BitmapImage? image=await Task.Run(async()=>{
            for(int i=0;i<30;i++)
            {
                await Task.Delay(80);
                try
                {
                    if(!File.Exists(file))continue;
                    var info=new FileInfo(file);
                    if(info.Length<=0)continue;
                    using var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
                    var bmp=new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption=BitmapCacheOption.OnLoad;
                    bmp.StreamSource=stream;
                    bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
                catch(IOException){}
                catch(NotSupportedException){return null;}
            }
            return null;
        });
        if(ending)return;
        bool copied=false;
        if(image!=null)
        {
            try{Clipboard.SetImage(image);copied=true;}
            catch(Exception ex) when(ex is ExternalException or COMException){}
        }
        if(!File.Exists(file))
        {
            Note(L("تعذّر حفظ لقطة الشاشة","Could not save screenshot"));
            return;
        }
        Note(copied?L("تم حفظ اللقطة ونسخها للحافظة","Screenshot saved & copied to clipboard"):L("تم حفظ اللقطة","Screenshot saved"),
            4500,L("فتح المجلد","Open folder"),()=>Process.Start(new ProcessStartInfo("explorer.exe",$"/select,\"{file}\""){UseShellExecute=true}));
    }
}
