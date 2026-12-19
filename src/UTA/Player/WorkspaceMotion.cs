using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace UTA.Player;

public partial class PlayerWindow
{
    bool dismissing;
    bool fadingControls;
    void RevealControls()
    {
        if(!fadingControls&&Transport.IsVisible)return;
        fadingControls=false;
        foreach(var bar in new[]{TopBar,Transport})
        {
            double from=bar.IsVisible?bar.Opacity:0;
            bar.BeginAnimation(OpacityProperty,MotionAllowed&&VideoActive?
                new DoubleAnimation(from,1,TimeSpan.FromMilliseconds(115)){FillBehavior=FillBehavior.Stop}:null);
        }
    }

    void HideControls(bool inside)
    {
        if(Transport.Visibility==Visibility.Collapsed)return;
        void Collapse()
        {
            fadingControls=false;
            TopBar.Visibility=Transport.Visibility=Visibility.Collapsed;
            TopBar.BeginAnimation(OpacityProperty,null);
            Transport.BeginAnimation(OpacityProperty,null);
        }
        if(!inside||!MotionAllowed){Collapse();return;}
        if(fadingControls)return;
        fadingControls=true;
        var duration=TimeSpan.FromMilliseconds(130);
        var fade=new DoubleAnimation(1,0,duration);
        fade.Completed+=(_,_)=>{
            if(!fadingControls)return;
            if(dragging||pane!=""||state?.Paused!=false||Transport.IsMouseOver||TopBar.IsMouseOver||volume.IsMouseCaptureWithin)Wake();
            else Collapse();
        };
        TopBar.BeginAnimation(OpacityProperty,new DoubleAnimation(1,0,duration));
        Transport.BeginAnimation(OpacityProperty,fade);
    }
    bool MotionAllowed => !check && !SystemShutdown && SystemParameters.ClientAreaAnimation &&
        IsVisible && WindowState!=WindowState.Minimized;

    // Animate the viewport, never the full stack of off-screen posters or the native MPV surface.
    internal void Reveal(FrameworkElement viewport)
    {
        if(!MotionAllowed || dismissing || ending)return;
        var rise=new TranslateTransform();
        viewport.RenderTransform=rise;
        var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
        var duration=TimeSpan.FromMilliseconds(185);
        rise.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(9,0,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
        viewport.BeginAnimation(OpacityProperty,new DoubleAnimation(.52,1,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
    }

    async Task DismissWorkspace()
    {
        if(!MotionAllowed)return;
        dismissing=true;
        Shell.IsHitTestVisible=false;
        var ease=new QuadraticEase{EasingMode=EasingMode.EaseInOut};
        var duration=TimeSpan.FromMilliseconds(145);
        try
        {
            if(hub?.IsVisible==true)
            {
                var shrink=new ScaleTransform();
                hub.RenderTransformOrigin=new Point(.5,.5);
                hub.RenderTransform=shrink;
                var scale=new DoubleAnimation(1,.982,duration){EasingFunction=ease};
                shrink.BeginAnimation(ScaleTransform.ScaleXProperty,scale);
                shrink.BeginAnimation(ScaleTransform.ScaleYProperty,scale);
            }
            Shell.BeginAnimation(OpacityProperty,new DoubleAnimation(1,0,duration){EasingFunction=ease});
            // No dependency on frame callbacks when the desktop is locked or obscured.
            await Task.Delay(duration);
            if(!SystemShutdown)Hide();
        }
        finally
        {
            Shell.BeginAnimation(OpacityProperty,null);
            if(hub!=null)hub.RenderTransform=Transform.Identity;
            Shell.IsHitTestVisible=true;
            dismissing=false;
        }
    }
}
