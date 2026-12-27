using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using UTA.Ui;

namespace UTA.Library;

internal sealed partial class Hub
{
    readonly Border toast=new(){
        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,
        BorderThickness=new(1),CornerRadius=new(13),Padding=new(12,6,8,6),
        Margin=new(16,56,16,16),MaxWidth=520,Visibility=Visibility.Collapsed,
        Background=Glass.Popup,BorderBrush=Glass.Edge
    };
    readonly DispatcherTimer toastTimer=new();
    void DismissToast()
    {
        toastTimer.Stop();
        toast.Visibility=Visibility.Collapsed;
        toast.Child=null;
    }
    internal void Notify(string text,bool warning=false,Action? review=null)
    {
        if(ending||!IsVisible||string.IsNullOrWhiteSpace(text))return;
        var row=new DockPanel();
        row.Children.Add(new PhIcon{Kind=warning?"info":"check",Size=19,
            Foreground=B(warning?"#FFCA87":mint),VerticalAlignment=VerticalAlignment.Center});
        var close=Btn(new PhIcon{Kind="x",Size=15,Foreground=B(muted)},DismissToast);
        close.Background=Brushes.Transparent;close.Padding=new(8,3,8,3);
        close.ToolTip=L("إغلاق","Dismiss");
        DockPanel.SetDock(close,Dock.Right);row.Children.Add(close);
        if(review!=null)
        {
            var open=Btn(L("التفاصيل","Details"),()=>{DismissToast();review();},true);
            DockPanel.SetDock(open,Dock.Right);row.Children.Add(open);
        }
        var label=T(text,14);
        label.MaxHeight=88;label.TextTrimming=TextTrimming.CharacterEllipsis;label.ToolTip=text;
        row.Children.Add(label);
        toast.Child=row;
        toast.Visibility=Visibility.Visible;
        Owner.Reveal(toast);
        toastTimer.Stop();
        toastTimer.Interval=TimeSpan.FromSeconds(review!=null?12:warning?7:3.5);
        toastTimer.Start();
    }

    internal bool ReviewingUpdate=>IsVisible&&page=="sources"&&settingsGroup==0;
    internal void ReviewUpdate()
    {
        if(page!="sources"||settingsGroup!=0)Owner.Remember();
        ClearFilters();detail="";page="sources";settingsGroup=0;
        Render();
        RestoreScroll(double.PositiveInfinity);
    }

    internal ContextMenu PopupMenu()=>Owner.CreateGlassMenu(arabic());

    static void OpenPopup(ContextMenu menu,FrameworkElement anchor)
    {
        menu.PlacementTarget=anchor;
        menu.Placement=PlacementMode.Bottom;
        menu.VerticalOffset=4;
        menu.IsOpen=true;
    }
}
