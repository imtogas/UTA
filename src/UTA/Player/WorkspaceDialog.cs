using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace UTA.Player;

internal static class WorkspaceDialog
{
    internal static bool Show(Window? owner,string message,bool arabic,bool question=true)
    {
        var window=new Window
        {
            Title="UTA",SizeToContent=SizeToContent.Height,Width=460,ResizeMode=ResizeMode.NoResize,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,
            FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI"),FontSize=15,
            Background=new SolidColorBrush(Color.FromRgb(27,29,34)),Foreground=Brushes.White,
            FlowDirection=arabic?FlowDirection.RightToLeft:FlowDirection.LeftToRight
        };
        if(owner?.IsVisible==true)window.Owner=owner;
        var content=new StackPanel{Margin=new(26)};
        content.Children.Add(new TextBlock{Text=question?(arabic?"تأكيد الإجراء":"Confirm action"):"UTA",
            FontSize=21,FontWeight=FontWeights.SemiBold,Margin=new(0,0,0,12)});
        window.Content=content;
        if(owner is PlayerWindow player)
        {
            if(player.TryFindResource(typeof(Button)) is Style buttons)window.Resources[typeof(Button)]=buttons;
            window.Loaded+=(_,_)=>player.Reveal(content);
        }
        content.Children.Add(new TextBlock{Text=message,TextWrapping=TextWrapping.Wrap,LineHeight=24});
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new(0,24,0,0)};
        content.Children.Add(actions);
        if(question)actions.Children.Add(new Button{Content=arabic?"إلغاء":"Cancel",IsCancel=true,IsDefault=true,MinWidth=100,Margin=new(8,0,8,0)});
        var button=new Button{Content=question?(arabic?"تأكيد":"Confirm"):(arabic?"إغلاق":"Close"),MinWidth=100,IsDefault=!question,
            Background=new SolidColorBrush(Color.FromRgb(101,223,178)),Foreground=Brushes.Black};
        button.Click+=(_,_)=>window.DialogResult=true;
        actions.Children.Add(button);
        return window.ShowDialog()==true;
    }
}
