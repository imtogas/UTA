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
        Background=B("#23262C"),BorderBrush=B("#395052")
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

    ContextMenu PopupMenu()
    {
        var menu=new ContextMenu{
            Background=B("#1D2025"),Foreground=B("#F2F5F8"),BorderBrush=B("#373B42"),
            BorderThickness=new(1),MinWidth=232,Padding=new(6),FontFamily=Owner.FontFamily,
            FontSize=14,FlowDirection=arabic()?FlowDirection.RightToLeft:FlowDirection.LeftToRight,
            MaxHeight=Math.Max(260,SystemParameters.WorkArea.Height-56)
        };
        var style=new Style(typeof(MenuItem));
        style.Setters.Add(new Setter(MinHeightProperty,38d));
        style.Setters.Add(new Setter(PaddingProperty,new Thickness(10,6,12,6)));
        style.Setters.Add(new Setter(ForegroundProperty,B("#E8EDF2")));
        var focus=new Trigger{Property=MenuItem.IsHighlightedProperty,Value=true};
        focus.Setters.Add(new Setter(BackgroundProperty,B("#21413D")));
        focus.Setters.Add(new Setter(ForegroundProperty,B(mint)));
        style.Triggers.Add(focus);
        menu.Resources[typeof(MenuItem)]=style;
        menu.Resources[SystemColors.HighlightBrushKey]=B("#21413D");
        menu.Resources[SystemColors.HighlightTextBrushKey]=B(mint);
        menu.Resources[SystemColors.MenuBrushKey]=menu.Background;
        menu.Opened+=(_,_)=>Owner.Reveal(menu);
        return menu;
    }

    static void OpenPopup(ContextMenu menu,FrameworkElement anchor)
    {
        menu.PlacementTarget=anchor;
        menu.Placement=PlacementMode.Bottom;
        menu.VerticalOffset=4;
        menu.IsOpen=true;
    }
}
