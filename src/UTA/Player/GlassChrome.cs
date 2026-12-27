using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using UTA.Ui;

namespace UTA.Player;

public partial class PlayerWindow
{
    void ButtonHint(object sender,RoutedEventArgs e)
    {
        if(sender is not Button button||button.ToolTip!=null)return;
        var label=AutomationProperties.GetName(button);
        if(!string.IsNullOrWhiteSpace(label))button.SetCurrentValue(ToolTipProperty,label);
        else if(button.Content is string {Length:>1} or TextBlock)
            button.SetBinding(ToolTipProperty,new System.Windows.Data.Binding(button.Content is TextBlock?"Content.Text":"Content"){Source=button});
    }

    void FormatTip(object sender,RoutedEventArgs e)
    {
        if(sender is not ContentPresenter {TemplatedParent:ToolTip tip} presenter)return;
        if(tip.Content is string text)
        {
            var fields=text.Split("   ",2,StringSplitOptions.TrimEntries);
            var row=new DockPanel{FlowDirection=prefs.Arabic?FlowDirection.RightToLeft:FlowDirection.LeftToRight};
            if(fields.Length==2&&fields[1].Length is >0 and <20)
            {
                var key=new Border{Padding=new(6,2,6,2),CornerRadius=new(5),Background=Glass.Inset,
                    Margin=new(10,0,0,0),Child=new TextBlock{Text=fields[1],FontWeight=FontWeights.SemiBold,
                    Foreground=Brush("#FF91A6"),FlowDirection=FlowDirection.LeftToRight}};
                DockPanel.SetDock(key,Dock.Right);
                row.Children.Add(key);
                text=fields[0];
            }
            row.Children.Add(new TextBlock{Text=text,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
            presenter.Content=row;
        }
        Reveal(presenter);
    }

    internal Border WindowCommands(bool player)
    {
        var row=new StackPanel{Orientation=Orientation.Horizontal,FlowDirection=FlowDirection.LeftToRight};
        Button Command(string glyph,string name,Action action)
        {
            var button=new Button{Content=glyph,Style=(Style)FindResource("Caption"),ToolTip=name,Focusable=false};
            AutomationProperties.SetName(button,name);
            button.Click+=(_,_)=>{if(player)Wake();action();};
            row.Children.Add(button);
            return button;
        }
        Command("\uE921",L("تصغير","Minimize"),()=>WindowState=WindowState.Minimized);
        var resize=Command("\uE922",L("تكبير","Maximize"),Maximize);
        void Refresh(object? sender,EventArgs e)
        {
            bool restore=full||WindowState==WindowState.Maximized;
            resize.Content=restore?"\uE923":"\uE922";
            string label=restore?L("استعادة","Restore"):L("تكبير","Maximize");
            resize.ToolTip=label;
            AutomationProperties.SetName(resize,label);
        }
        row.Loaded+=(_,e)=>{Refresh(null,e);StateChanged+=Refresh;};
        row.Unloaded+=(_,_)=>StateChanged-=Refresh;
        resize.MouseEnter+=(_,e)=>Refresh(null,e);
        Command("\uE8BB",L("إغلاق","Close")+"   Alt+F4",Close).Tag="Close";
        if(player)return new Border{Child=row,VerticalAlignment=VerticalAlignment.Center};
        return new Border{Child=row,Background=Glass.Inset,CornerRadius=new(12),Padding=new(2),
            BorderBrush=Glass.Line,BorderThickness=new(1),VerticalAlignment=VerticalAlignment.Center,Margin=new(4,0,4,0)};
    }
}
