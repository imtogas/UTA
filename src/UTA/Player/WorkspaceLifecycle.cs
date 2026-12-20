using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using UTA.App;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

namespace UTA.Player;

public partial class PlayerWindow
{
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static string WorkspaceStartupId=>AppInfo.WindowsProfile+" Workspace";
    Forms.NotifyIcon? workspaceTray;
    bool SystemShutdown;
    bool exitWorkspace, exitingCapture, changingTray;
    volatile bool inTray;
    internal bool LibrarySuspended=>VideoActive||inTray;
    internal static bool StartupEnabled
    {
        get{using var key=Registry.CurrentUser.OpenSubKey(RunKey);return key?.GetValue(WorkspaceStartupId) is string;}
    }
    internal static void StartWithWindows(bool enabled)
    {
        using var key=Registry.CurrentUser.CreateSubKey(RunKey);
        if(enabled)key.SetValue(WorkspaceStartupId,$"\"{Environment.ProcessPath}\" --workspace-startup");
        else key.DeleteValue(WorkspaceStartupId,false);
    }
    internal string StartupPage{get=>prefs.StartupPage;set=>prefs.StartupPage=value;}
    internal bool StartInTray
    {
        get => prefs.StartInTray;
        set => SaveStartupPreference(() => { prefs.StartInTray=value; prefs.StartMinimized=false; });
    }
    internal bool AutoStartCapture
    {
        get => prefs.AutoStartCapture;
        set => SaveStartupPreference(() => prefs.AutoStartCapture=value);
    }
    internal bool AutoEnableReplay
    {
        get => prefs.AutoEnableReplay;
        set => SaveStartupPreference(() => prefs.AutoEnableReplay=value);
    }
    void SaveStartupPreference(Action change)
    {
        var saved=LocalFiles.Read<PlayerPrefs>(Preferences);
        change();
        try { if(!check) LocalFiles.Write(Preferences,prefs); }
        catch
        {
            prefs.StartInTray=saved.StartInTray;
            prefs.StartMinimized=saved.StartMinimized;
            prefs.AutoStartCapture=saved.AutoStartCapture;
            prefs.AutoEnableReplay=saved.AutoEnableReplay;
            throw;
        }
    }

    bool startupPagePending;
    void StartWorkspace()
    {
        if(prefs.AutoStartCapture)
        {
            try { LaunchCapture(background:true); }
            catch(Exception e) when(e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
            {
                AppLog.Write(folder,"Capture startup: "+e.Message);
            }
        }
        if(prefs.StartInTray)
        {
            startupPagePending=true;
            MoveToTray(); // First show is deferred until explicit activation.
        }
        else
        {
            if(File.Exists(Path.Combine(folder,"Catalog","media.db")))EnsureHub();
            ShowStartupPage();
            if(prefs.StartMinimized)Dispatcher.BeginInvoke(()=>WindowState=WindowState.Minimized);
        }
    }

    internal static string[] CaptureArguments(bool background,bool enableReplay) =>
        !background ? ["--capture"]
        : enableReplay ? ["--background","--workspace-capture","--enable-replay"]
        : ["--background","--workspace-capture"];

    internal void LaunchCapture(bool background)
    {
        var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false};
        foreach(var argument in CaptureArguments(background,prefs.AutoEnableReplay))start.ArgumentList.Add(argument);
        using var process=Process.Start(start);
    }
    internal bool MinimizeToTray{get=>prefs.MinimizeToTray;set=>prefs.MinimizeToTray=value;}
    internal bool CloseToTray{get=>prefs.CloseToTray;set=>prefs.CloseToTray=value;}
    void ShowStartupPage()
    {
        if(prefs.StartupPage=="library")EnsureHub().Open("library");
        else if(prefs.StartupPage!="player")EnsureHub().Open("home");
    }
    void SetupWorkspaceLifecycle()
    {
        Application.Current.SessionEnding+=(_,_)=>SystemShutdown=true;
        StateChanged+=(_,_)=>{if(!ending && !changingTray && WindowState==WindowState.Minimized && prefs.MinimizeToTray)MoveToTray();};
    }
    async void MoveToTray(bool animate=false)
    {
        if(changingTray||inTray||ending)return;
        changingTray=true;
        try
        {
            if(!check)
            {
                workspaceTray??=BuildWorkspaceTray();
                workspaceTray.Visible=true;
            }
            if(animate)
            {
                // Leave Closing before Hide(), even with Windows animations disabled.
                await Task.Yield();
                await DismissWorkspace();
            }
            inTray=true;Hide();timer.Stop();++playVersion;
            HideSide();
            var playing=engine;
            playing?.Stop();
            if(playing?.Worker is Task worker)await worker;
            if(retiring is Task release)await release;
            if(ending)return;
            FlushPicture();engine=null;state=null;details=null;currentPlan=null;titlePicture=null;retiring=null;if(!startupPagePending)Idle();
            if(!check)LocalFiles.Write(Preferences,prefs);
        }
        catch(Exception ex){ShowFromTray();Error(ex.Message);}
        finally{changingTray=false;ResumePending();}
    }
    Forms.NotifyIcon BuildWorkspaceTray()
    {
        var icon=new Forms.NotifyIcon{
            Text=AppInfo.Name,
            Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??System.Drawing.SystemIcons.Application
        };
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add(L("فتح UTA","Open UTA"),null,(_,_)=>Post(ShowFromTray));
        menu.Items.Add(L("إنهاء ","Exit ")+AppInfo.Name,null,(_,_)=>Post(ExitDev));
        icon.ContextMenuStrip=menu;
        icon.DoubleClick+=(_,_)=>Post(ShowFromTray);
        return icon;
    }
    void ShowFromTray()=>RestoreWorkspace(false);
    void RestoreWorkspace(bool home)
    {
        if(ending)return;
        if(changingTray||returning){restorePending=true;homePending|=home;return;}
        bool first=startupPagePending;
        bool hidden=!IsVisible;
        inTray=false;
        if(hidden)Show();
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        startupPagePending=false;
        if(workspaceTray!=null)workspaceTray.Visible=false;
        timer.Start();if(!check)Activate();Wake();
        if(home)
        {
            if(engine!=null||mini||full||opening)Navigate("home");
            else {HideSide();EnsureHub().ShowHome();}
        }
        else if(first)ShowStartupPage();
        else if(hidden && hub?.IsVisible==true)hub.Open();
    }
    internal async void ExitDev()
    {
        if(ending||exitingCapture)return;
        exitingCapture=true;
        try
        {
            if(Mutex.TryOpenExisting(AppInfo.EngineMutex,out var lease))
            {
                lease.Dispose();
                bool answer=WorkspaceDialog.Show(this,L("سيوقف إنهاء UTA التسجيل الحالي والإعادة الفورية والحفظ الذكي لهذه النسخة. هل تريد الخروج؟",
                    "Exit UTA? Recording, Instant Replay and Smart Save in this instance will stop."),prefs.Arabic);
                if(!answer)return;
                if(await PipeClient.SendAsync("exit",1800) is not {Length:>0})
                {
                    ShowFromTray();
                    Error(L("تعذر إنهاء محرك الالتقاط. استخدم أيقونة التصوير في شريط النظام.","Could not exit Capture. Use the Capture tray icon."));
                    return;
                }
            }
            exitWorkspace=true;
            Close();
        }
        catch(Exception ex){ShowFromTray();Error(ex.Message);}
        finally{exitingCapture=false;}
    }
    internal void CloseWorkspaceOnly()
    {
        exitWorkspace=true;Close();
    }
    void ReleaseWorkspaceTray()
    {
        if(workspaceTray==null)return;
        workspaceTray.Visible=false;
        workspaceTray.ContextMenuStrip?.Dispose();
        workspaceTray.Icon?.Dispose();
        workspaceTray.Dispose();
    }
}
