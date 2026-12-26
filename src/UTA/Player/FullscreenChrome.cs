using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace UTA.Player;

public partial class PlayerWindow
{
    // The player owns a native child HWND. WPF siblings cannot draw over it.
    // Limit transparent windows to the control strips, leaving video input native.
    Popup? upper,lower,drawer;
    bool floating=>upper!=null;

    Popup Layer(FrameworkElement content)
    {
        var layer=new Popup{PlacementTarget=Shell,Placement=PlacementMode.Relative,
            AllowsTransparency=true,StaysOpen=true,Child=content,Focusable=false};
        Shell.Children.Add(layer);
        return layer;
    }

    void WireChrome()
    {
        Shell.SizeChanged+=(_,_)=>LayoutChrome();
        LocationChanged+=(_,_)=>LayoutChrome();
        IsVisibleChanged+=(_,_)=>SyncChrome();
        StateChanged+=(_,_)=>SyncChrome();
        Deactivated+=(_,_)=>SyncChrome();
        Activated+=(_,_)=>SyncChrome();
        Side.IsVisibleChanged+=(_,_)=>{if(floating && Side.Visibility==Visibility.Collapsed)SyncChrome();};
        SizeChanged+=(_,_)=>LayoutChrome();
    }

    internal void FloatChrome(bool show)
    {
        if(show==floating)return;
        if(show)
        {
            Shell.Children.Remove(TopBar);
            Shell.Children.Remove(Transport);
            Shell.Children.Remove(Alerts);
            Stage.Children.Remove(Side);
            var header=new Border{Child=TopBar,CornerRadius=new(15),Background=Brush("#DB101217"),
                BorderBrush=Brush("#3FFFFFFF"),BorderThickness=new(1)};
            var footer=new StackPanel{Children={Alerts,Transport}};
            var panel=new Border{Child=Side,CornerRadius=new(16),Padding=new(3),
                Background=Brush("#181A1E"),BorderBrush=Brush("#303238"),BorderThickness=new(1)};
            Side.Background=Brushes.Transparent;Side.BorderThickness=new(0);
            FileTitle.FontSize=17;FileTitle.FontWeight=FontWeights.SemiBold;FileTitle.Foreground=Brushes.White;
            upper=Layer(header);lower=Layer(footer);drawer=Layer(panel);
            footer.SizeChanged+=FooterSize;
            LayoutChrome();
        }
        else
        {
            var footer=(StackPanel)lower!.Child;
            footer.SizeChanged-=FooterSize;
            foreach(var layer in new[]{upper!,lower,drawer!})
            {
                layer.IsOpen=false;
                if(layer.Child is Border border)border.Child=null;
                else footer.Children.Clear();
                layer.Child=null;
                Shell.Children.Remove(layer);
            }
            upper=lower=drawer=null;
            Side.Background=Brush("#181A1E");Side.BorderThickness=new(1,0,0,0);
            FileTitle.FontSize=13;FileTitle.FontWeight=FontWeights.Normal;FileTitle.Foreground=Brush("#BBC6D6");
            // The library spans all four rows and must remain above the restored player.
            int index=Shell.Children.IndexOf(Stage);
            Shell.Children.Insert(index,TopBar);
            Shell.Children.Insert(index+2,Alerts);
            Shell.Children.Insert(index+3,Transport);
            Stage.Children.Add(Side);
        }
        FileTitle.Text=NowPlaying(state?.Path);
    }

    void FooterSize(object sender,SizeChangedEventArgs e)=>LayoutChrome();

    void LayoutChrome()
    {
        if(upper==null||lower==null||drawer==null||Shell.ActualWidth<=0)return;
        double width=Shell.ActualWidth,height=Shell.ActualHeight;
        double topWidth=Math.Min(1600,width-32),barWidth=Math.Min(1120,width-12);
        double y=Math.Max(88,height-Math.Max(90,lower.Child.RenderSize.Height)-14);
        void Place(Popup popup,double x,double top,double w)
        {
            ((FrameworkElement)popup.Child).Width=Math.Max(1,w);
            popup.HorizontalOffset=x;popup.VerticalOffset=top;
        }
        Place(upper,(width-topWidth)/2,14,topWidth);
        Place(lower,(width-barWidth)/2,y,barWidth);
        Place(drawer,prefs.Arabic?16:width-Side.Width-24,90,Side.Width+8);
        ((FrameworkElement)drawer.Child).Height=Math.Max(90,y-98);
        SyncChrome();
    }

    void SyncChrome()
    {
        if(upper==null||lower==null||drawer==null)return;
        bool active=IsVisible&&IsActive&&!ending&&!changingTray&&WindowState!=WindowState.Minimized;
        upper.IsOpen=active&&TopBar.Visibility==Visibility.Visible;
        lower.IsOpen=active&&(Transport.Visibility==Visibility.Visible||Notice.Visibility==Visibility.Visible||EpisodeActions.Visibility==Visibility.Visible);
        drawer.IsOpen=active&&Side.Visibility==Visibility.Visible;
    }

    string NowPlaying(string? path)
    {
        if(string.IsNullOrWhiteSpace(path))return L("المشغّل","Player");
        if(!floating)return Path.GetFileName(path);
        if(currentPlan is {} plan && plan.Files.TryGetValue(path,out var file))
        {
            var title=plan.Work.Title!=""?plan.Work.Title:plan.Work.Data?.Title??Library.MediaName.Display(file.Name.Title);
            return file.Name.Episode>0?title+"    ·    "+file.Name.Slot:title;
        }
        return Path.GetFileNameWithoutExtension(path);
    }
}
