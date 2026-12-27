using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace UTA.Player;

public partial class PlayerWindow
{
    void StyleDropdown(object sender,RoutedEventArgs e)
    {
        if(sender is System.Windows.Controls.ComboBox combo &&
            combo.Template?.FindName("PART_Popup",combo) is System.Windows.Controls.Primitives.Popup popup &&
            popup.AllowsTransparency && !popup.IsOpen)
            popup.PopupAnimation=SystemParameters.ClientAreaAnimation?System.Windows.Controls.Primitives.PopupAnimation.Fade:
                System.Windows.Controls.Primitives.PopupAnimation.None;
    }
    void SlideSwitch(object sender,RoutedEventArgs e)
    {
        if(sender is not System.Windows.Controls.CheckBox box || !box.IsLoaded || !MotionAllowed ||
            box.Template.FindName("SwitchKnob",box) is not FrameworkElement knob)return;
        var offset=new TranslateTransform();
        knob.RenderTransform=offset;
        offset.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(box.IsChecked==true?-18:18,0,
            TimeSpan.FromMilliseconds(145)){EasingFunction=new CubicEase(),FillBehavior=FillBehavior.Stop});
    }
    void PressFace(object sender,System.Windows.Input.MouseButtonEventArgs e)
    {
        if(!MotionAllowed||sender is not System.Windows.Controls.Button button||
            button.Template.FindName("Face",button) is not FrameworkElement face)return;
        var transform=new ScaleTransform();
        face.RenderTransformOrigin=new(.5,.5);
        face.RenderTransform=transform;
        var down=new DoubleAnimation(1,.96,TimeSpan.FromMilliseconds(75))
            {AutoReverse=true,FillBehavior=FillBehavior.Stop,EasingFunction=new QuadraticEase()};
        transform.BeginAnimation(ScaleTransform.ScaleXProperty,down);
        transform.BeginAnimation(ScaleTransform.ScaleYProperty,down);
    }
    internal void CardMotion(FrameworkElement card)
    {
        if(!MotionAllowed)return;
        var lift=new TranslateTransform();
        card.RenderTransform=lift;
        void Move(double y)=>lift.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(y,TimeSpan.FromMilliseconds(160)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
        card.MouseEnter+=(_,_)=>Move(-3);
        card.MouseLeave+=(_,_)=>Move(0);
    }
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
                new DoubleAnimation(from,1,TimeSpan.FromMilliseconds(125)){FillBehavior=FillBehavior.Stop}:null);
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
            SyncChrome();
        }
        if(!inside||!MotionAllowed){Collapse();return;}
        if(fadingControls)return;
        fadingControls=true;
        var duration=TimeSpan.FromMilliseconds(130);
        var fade=new DoubleAnimation(1,0,duration);
        fade.Completed+=(_,_)=>{
            if(!fadingControls)return;
            if(HeaderMenuOpen||QuickVisible||dragging||pane!=""||state?.Paused!=false||Transport.IsMouseOver||TopBar.IsMouseOver||volume.IsMouseCaptureWithin)Wake();
            else Collapse();
        };
        TopBar.BeginAnimation(OpacityProperty,new DoubleAnimation(1,0,duration));
        Transport.BeginAnimation(OpacityProperty,fade);
    }
    internal bool DialogMotion=>MotionAllowed&&!ending;
    bool MotionAllowed => !check && !SystemShutdown && SystemParameters.ClientAreaAnimation &&
        IsVisible && WindowState!=WindowState.Minimized;

    // Animate the viewport, never the full stack of off-screen posters or the native MPV surface.
    internal void Reveal(FrameworkElement viewport)
    {
        if(!MotionAllowed || dismissing || ending)return;
        // Reversing direction mid-transition should not flash back to the first frame.
        bool interrupted=viewport.HasAnimatedProperties && viewport.Opacity<.999;
        double start=interrupted?viewport.Opacity:.78;
        var rise=new TranslateTransform();
        viewport.RenderTransform=rise;
        var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
        var duration=TimeSpan.FromMilliseconds(175);
        rise.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(interrupted?2:6,0,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
        viewport.BeginAnimation(OpacityProperty,new DoubleAnimation(start,1,duration){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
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
                var slide=new TranslateTransform();
                hub.RenderTransform=slide;
                slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(0,7,duration){EasingFunction=ease});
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
