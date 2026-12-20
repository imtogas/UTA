using System.Windows;
using System.Text.RegularExpressions;
using UTA.Library;
namespace UTA.Player;

public partial class PlayerWindow
{
    EventWaitHandle? activation,homeSignal;
    RegisteredWaitHandle? activationWatch,homeWatch;
    internal static readonly string HomeName=@"Local\"+AppInfo.WindowsAppId+".ShowHome";
    bool homePending,restorePending;
    void ListenHome(bool standalone=false)
    {
        homeSignal=new EventWaitHandle(false,EventResetMode.AutoReset,HomeName,out bool first);
        if(standalone&&!first){homeSignal.Dispose();homeSignal=null;return;}
        homeWatch=ThreadPool.RegisterWaitForSingleObject(homeSignal,(_,_)=>Post(()=>RestoreWorkspace(true)),null,-1,false);
        if(!standalone && EventWaitHandle.TryOpenExisting(HomeName+".Activate",out activation))
            activationWatch=ThreadPool.RegisterWaitForSingleObject(activation,(_,_)=>Post(ShowFromTray),null,-1,false);
    }
    void ResumePending()
    {
        if(ending||changingTray||returning||!restorePending)return;
        bool home=homePending;
        restorePending=homePending=false;
        Post(()=>RestoreWorkspace(home));
    }
    internal bool Testing=>check;
    Hub? hub;
    QueuePlan? currentPlan;
    Hub EnsureHub()
    {
        if(hub!=null)return hub;
        hub=new Hub(this,folder,()=>prefs.Arabic,(files,kind,plan)=>StartQueue(new(files,kind),plan));
        System.Windows.Controls.Grid.SetRowSpan(hub,4);Shell.Children.Add(hub);
        return hub;
    }
    internal bool SidebarCollapsed{get=>prefs.SidebarCollapsed;set=>prefs.SidebarCollapsed=value;}
    internal int PosterWidth{get=>prefs.PosterWidth is 115 or 180?prefs.PosterWidth:150;set=>prefs.PosterWidth=value;}
    internal string? LastPath{get{Last();return recent?.Path;}}
    internal void Section(string name)
    {
        if(name=="exit"){ExitDev();return;}
        if(name=="lang"){prefs.Arabic=!prefs.Arabic;Headers();return;}
        if(name=="file"){Choose();return;}
        if(name=="folder"){ChooseFolder();return;}
        if(name=="resume"){Resume(this,new RoutedEventArgs());return;}
        if(hub?.IsVisible==true)Remember();
        hub?.Hide();HideSide();Wake();
        if(name=="player")Reveal(Landing);
        if(name=="about")Switch("about");
        if(name.StartsWith("player-settings "))Switch(name["player-settings ".Length..]);
    }
    bool returning;
    void OpenLibrary()=>Navigate("library");
    internal void Navigate(string target)=>Navigate(target,null);
    async void Navigate(string target,Visit? visit)
    {
        if(returning)return;
        if(visit==null && target is "library" or "home" or "episodes")Remember();
        returning=true;++playVersion;
        try
        {
            var current=state?.Path;
            if(mini)Mini();if(full)Full();HideSide();
            var old=engine;
            if(old!=null)
            {
                old.Stop();
                if(old.Worker!=null)await old.Worker;
                if(ending)return;
            }
            FlushPicture();engine=null;state=null;details=null;currentPlan=null;Idle();
            if(visit!=null){returning=false;RestoreVisit(visit);return;}
            var view=EnsureHub();
            if(target=="episodes"||target=="back"&&current is {Length:>0})view.Episodes(current);
            else view.Open(target=="back"?null:target);
        }
        catch(Exception ex){Error(ex.Message);}
        finally{returning=false;ResumePending();}
    }
    void SkipSegment(bool endingPart)
    {
        var w=currentPlan?.Work;
        if(w==null)return;
        engine?.Send(m=>{
            double now=m.Number("time-pos"),duration=m.Number("duration");
            int n=m.Int("chapter-list/count"),i=m.Int("chapter");
            double target=0;
            if(i>=0 && i<n && Regex.IsMatch(m.Get($"chapter-list/{i}/title"),
                endingPart?@"(?i)\b(ED\d*|end credits|ending|outro|النهاية)\b":@"(?i)\b(OP\d*|opening|intro|المقدمة)\b"))
                target=i+1<n?m.Number($"chapter-list/{i+1}/time"):endingPart?duration:0;
            if(target==0)target=endingPart?w.Ending>0 && now>=duration-w.Ending?duration:0:w.Intro;
            if(target<=now || target>duration || target==duration&&!endingPart)
            {Post(()=>Note(L("لا يوجد توقيت موثوق هنا","No timing available here")));return;}
            m.Command("seek",Mpv.F(target),"absolute+exact");
        });
    }
}
