using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using UTA.Ui;

namespace UTA.Player;

public partial class PlayerWindow
{
    Button quickButton=null!;
    Popup? quickPopup,hudPopup;
    long hudUntil;
    bool holdingHud;
    bool QuickVisible=>quickPopup?.IsOpen==true;

    void CloseQuick()
    {
        if(quickPopup==null)return;
        quickPopup.IsOpen=false;
    }

    void ToggleQuick()
    {
        if(QuickVisible){CloseQuick();return;}
        if(pane!=""||Side.Visibility==Visibility.Visible)HideSide();
        var glass=QuickPanel(details?.Audio??[],details?.Subs??[],state?.Audio??-1,state?.Sub??-1);
        glass.Width=Math.Clamp(Transport.ActualWidth-20,340,674);
        var popup=quickPopup=new Popup{Child=glass,PlacementTarget=Transport,Placement=PlacementMode.Top,
            HorizontalOffset=(Transport.ActualWidth-glass.Width)/2,VerticalOffset=-10,AllowsTransparency=true,StaysOpen=false};
        // Keep the dropdown resources from the player window across the native video HWND.
        Shell.Children.Add(popup);
        var anchor=quickButton;
        anchor.Foreground=Brush("#65DFB2");
        anchor.IsHitTestVisible=false;
        popup.Closed+=(_,_)=>{
            anchor.ClearValue(ForegroundProperty);
            anchor.IsHitTestVisible=true;
            Shell.Children.Remove(popup);
            if(quickPopup==popup)quickPopup=null;
        };
        popup.IsOpen=true;
        Reveal(glass);
    }

    internal Border QuickPanel(Track[] audio,Track[] subs,int aid,int sid)
    {
        var row=new UniformGrid{Columns=3};
        void Picker(string glyph,string name,string[] labels,int index,Action<int> choose)
        {
            var stack=new StackPanel{Margin=new(5,0,5,0)};
            stack.Children.Add(new StackPanel{Orientation=Orientation.Horizontal,Margin=new(3,0,0,7),Children={
                new PhIcon{Kind=glyph,Size=16,Foreground=Brush("#65DFB2"),VerticalAlignment=VerticalAlignment.Center},
                new TextBlock{Text=name,Margin=new(7,0,7,0),Foreground=Brushes.White,FontSize=13,FontWeight=FontWeights.SemiBold}}});
            var choices=new ComboBox{ItemsSource=labels,SelectedIndex=index,MaxDropDownHeight=260,
                FlowDirection=FlowDirection.LeftToRight,IsEnabled=labels.Length>1,MinWidth=0};
            System.Windows.Automation.AutomationProperties.SetName(choices,name);
            choices.SelectionChanged+=(_,_)=>{
                if(choices.SelectedIndex<0)return;
                choose(choices.SelectedIndex);
                CloseQuick();
                Shell.Focus();
            };
            stack.Children.Add(choices);
            row.Children.Add(stack);
        }
        void TrackPicker(string glyph,string label,Track[] tracks,int id,string key)
        {
            string[] options=[L("إيقاف","Off"),..tracks.Select(t=>t.Label)];
            Picker(glyph,label,options,1+Array.FindIndex(tracks,t=>t.Id==id),
                i=>engine?.TrackOption(key,i==0?"no":tracks[i-1].Id.ToString()));
        }
        Picker("sparkle",L("جودة الفيديو","Picture quality"),Picture.Presets,
            Array.IndexOf(Picture.Presets,ActivePicture.Preset),i=>SelectQuality(Picture.Presets[i]));
        TrackPicker("closed-captioning",L("الترجمة","Subtitles"),subs,sid,"sid");
        TrackPicker("speaker-high",L("الصوت","Audio"),audio,aid,"aid");
        var panel=Glass.Panel(row,new(10,14,10,14),18);
        panel.FlowDirection=prefs.Arabic?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
        return panel;
    }

    internal Border HudPanel(string icon,string text,double? level=null)
    {
        var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        row.Children.Add(new PhIcon{Kind=icon,Size=21,Foreground=Brush("#65DFB2"),VerticalAlignment=VerticalAlignment.Center});
        if(level is double fraction)
        {
            var meter=new Grid{Width=102,Height=5,VerticalAlignment=VerticalAlignment.Center,Margin=new(12,0,0,0)};
            meter.Children.Add(new Border{CornerRadius=new(3),Background=Brush("#40FFFFFF")});
            meter.Children.Add(new Border{CornerRadius=new(3),Background=Brush("#65DFB2"),
                Width=102*Math.Clamp(fraction,0,1),HorizontalAlignment=HorizontalAlignment.Left});
            row.Children.Add(meter);
        }
        row.Children.Add(new TextBlock{Text=text,Foreground=Brushes.White,Margin=new(11,0,0,0),
            FontSize=16,FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center});
        return Glass.Panel(row,new(17,10,17,10),24);
    }
    void Feedback(string text,string icon="sparkle",double? level=null,bool hold=false)
    {
        if(!VideoActive||!IsActive||ending)return;
        if(hudPopup==null)
        {
            hudPopup=new Popup{PlacementTarget=Shell,Placement=PlacementMode.Relative,AllowsTransparency=true,
                StaysOpen=true,Focusable=false,IsHitTestVisible=false};
            Shell.Children.Add(hudPopup);
        }
        var panel=HudPanel(icon,text,level);
        panel.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        hudPopup.HorizontalOffset=Math.Max(0,(Shell.ActualWidth-panel.DesiredSize.Width)/2);
        hudPopup.VerticalOffset=mini?8:Math.Min(108,Shell.ActualHeight*.2);
        hudPopup.Child=panel;
        holdingHud=hold;
        hudUntil=Environment.TickCount64+900;
        if(!hudPopup.IsOpen){hudPopup.IsOpen=true;Reveal(panel);}
    }
    void HideHud()
    {
        holdingHud=false;
        if(hudPopup!=null)hudPopup.IsOpen=false;
    }
    void DismissOverlays(){CloseQuick();HideHud();}
}
