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
            var header=new Border{Child=TopBar};
            var footer=new StackPanel{Children={Alerts,Transport}};
            var panel=Ui.Glass.Panel(Side,new(3));
            Side.Background=Brushes.Transparent;Side.BorderThickness=new(0);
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
            Ui.Glass.Style(Side,18);
            // The library spans all four rows and must remain above the restored player.
            int index=Shell.Children.IndexOf(Stage);
            Shell.Children.Insert(index,TopBar);
            Shell.Children.Insert(index+2,Alerts);
            Shell.Children.Insert(index+3,Transport);
            Stage.Children.Add(Side);
        }
        SetMiniControls();
    }

    void FooterSize(object sender,SizeChangedEventArgs e)=>LayoutChrome();

    void LayoutChrome()
    {
        if(upper==null||lower==null||drawer==null||Shell.ActualWidth<=0)return;
        double width=Shell.ActualWidth,height=Shell.ActualHeight;
        double barWidth=Math.Min(1440,Math.Max(width*.76,Math.Min(780,width-12)));
        double y=Math.Max(88,height-Math.Max(90,lower.Child.RenderSize.Height)-14);
        void Place(Popup popup,double x,double top,double w)
        {
            ((FrameworkElement)popup.Child).Width=Math.Max(1,w);
            popup.HorizontalOffset=x;popup.VerticalOffset=top;
        }
        Place(upper,0,0,width);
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

    internal void SetPlayingTitle(string? path)
    {
        EpisodeCaption.Visibility=Visibility.Collapsed;
        FileTitle.ToolTip=null;
        if(string.IsNullOrWhiteSpace(path)){FileTitle.Text=L("المشغّل","Player");return;}
        FileTitle.ToolTip=Path.GetFileName(path);
        FileTitle.Text=Path.GetFileNameWithoutExtension(path);
        Library.MediaName name;
        if(currentPlan is {} plan && plan.Files.TryGetValue(path,out var file))
        {
            name=file.Name;
            FileTitle.Text=plan.Work.Title!=""?plan.Work.Title:plan.Work.Data?.Title??Library.MediaName.Display(name.Title);
        }
        else
        {
            if(!Path.IsPathFullyQualified(path))return;
            try{name=Library.MediaName.Parse(path,category);}
            catch(Exception ex) when(ex is ArgumentException or IOException or NotSupportedException){return;}
            if(name.Episode<=0||string.IsNullOrWhiteSpace(name.Title))return;
            FileTitle.Text=Library.MediaName.Display(name.Title);
        }
        if(name.Episode<=0)return;
        EpisodeCaption.Visibility=Visibility.Visible;
        EpisodeTitle.Text=name.Season>1||name.Part!=""||name.End>name.Episode?name.Slot:
            L($"الحلقة {name.Episode}",$"Episode {name.Episode}");
    }
}
