using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
namespace UTA.Player;

internal static class WorkspaceDialog
{
    internal static bool Show(Window? owner,string message,bool arabic,bool question=true)=>
        Present(Create(owner,message,arabic,question))==true;

    internal static Window Create(Window? owner,string message,bool arabic,bool question=true)
    {
        var window=new Window
        {
            Title="UTA",SizeToContent=SizeToContent.Height,Width=460,ResizeMode=ResizeMode.NoResize,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,
            FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI"),FontSize=15,
            WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=Brushes.Transparent,
            Foreground=Brushes.White,UseLayoutRounding=true,
            FlowDirection=arabic?FlowDirection.RightToLeft:FlowDirection.LeftToRight
        };
        if(owner?.IsVisible==true)window.Owner=owner;
        var content=new StackPanel{Margin=new(24,17,24,22)};
        var frame=Ui.Glass.Panel(content,new(0),20);
        frame.Background=Ui.Glass.Popup;
        window.Content=frame;
        if(owner?.TryFindResource(typeof(Button)) is Style buttons)window.Resources[typeof(Button)]=buttons;
        var head=new DockPanel{Background=Brushes.Transparent,Margin=new(0,0,0,12)};
        head.MouseLeftButtonDown+=(_,e)=>{if(e.LeftButton==System.Windows.Input.MouseButtonState.Pressed)window.DragMove();};
        var close=new Button{Content=new Ui.PhIcon{Kind="x",Size=16},Tag="Round",Width=32,Height=32,
            Padding=new(0),Margin=new(0),ToolTip=arabic?"إغلاق":"Close",Background=Ui.Glass.Inset};
        System.Windows.Automation.AutomationProperties.SetName(close,close.ToolTip.ToString()!);
        close.Click+=(_,_)=>window.Close();
        DockPanel.SetDock(close,Dock.Right);
        head.Children.Add(close);
        head.Children.Add(new TextBlock{Text=question?(arabic?"تأكيد الإجراء":"Confirm action"):"UTA",
            VerticalAlignment=VerticalAlignment.Center,FontSize=21,FontWeight=FontWeights.SemiBold});
        content.Children.Add(head);
        content.Children.Add(new TextBlock{Text=message,TextWrapping=TextWrapping.Wrap,LineHeight=24,Foreground=new SolidColorBrush(Color.FromRgb(226,218,228))});
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new(0,24,0,0)};
        content.Children.Add(actions);
        if(question)actions.Children.Add(new Button{Content=arabic?"إلغاء":"Cancel",IsCancel=true,IsDefault=true,MinWidth=100,Margin=new(8,0,8,0)});
        var button=new Button{Content=question?(arabic?"تأكيد":"Confirm"):(arabic?"إغلاق":"Close"),MinWidth=100,IsDefault=!question,
            Background=Ui.Genesis.Brush("#65DFB2"),Foreground=Brushes.Black};
        button.Click+=(_,_)=>window.DialogResult=true;
        actions.Children.Add(button);
        return window;
    }

    internal static bool? Present(Window window)
    {
        if(window.Owner is not PlayerWindow player||window.Content is not FrameworkElement content||
            !player.IsVisible)return window.ShowDialog();
        var shade=new Border{Background=new SolidColorBrush(Color.FromArgb(128,6,3,10)),IsHitTestVisible=false};
        Panel.SetZIndex(shade,1000);
        Grid.SetRowSpan(shade,player.Shell.RowDefinitions.Count);
        var scale=new ScaleTransform();
        bool closing=false,finished=false;
        void Animate(bool open)
        {
            var duration=TimeSpan.FromMilliseconds(open?175:125);
            var zoom=new DoubleAnimation(open ? .96 : 1,open?1:.96,duration){EasingFunction=new CubicEase()};
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,zoom);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,zoom);
            var fade=new DoubleAnimation(open?0:1,open?1:0,duration);
            shade.BeginAnimation(UIElement.OpacityProperty,fade);
            window.BeginAnimation(UIElement.OpacityProperty,fade);
        }
        if(player.DialogMotion)
        {
            content.RenderTransformOrigin=new(.5,.5);
            content.RenderTransform=scale;
            window.Loaded+=(_,_)=>Animate(true);
            // Register last so validation and ongoing writes can veto closing first.
            window.Closing+=async (_,e)=>{
                if(e.Cancel||finished||!window.IsVisible||!player.DialogMotion)return;
                e.Cancel=true;
                if(closing)return;
                closing=true;
                bool? result=window.DialogResult;
                content.IsEnabled=false;
                Animate(false);
                await Task.Delay(135);
                if(!window.IsVisible)return;
                finished=true;
                if(result.HasValue&&window.DialogResult!=result)window.DialogResult=result;
                else window.Close();
            };
        }
        player.Shell.Children.Add(shade);
        try{return window.ShowDialog();}
        finally{player.Shell.Children.Remove(shade);}
    }
}
