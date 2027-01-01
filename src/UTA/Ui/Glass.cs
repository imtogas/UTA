using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace UTA.Ui;

// Only the rim reacts to input. The native video surface stays independent.
public static class Glass
{
    static LinearGradientBrush Finish(params (string hex,double position)[] stops)
    {
        var brush=new LinearGradientBrush{StartPoint=new(0,0),EndPoint=new(.25,1)};
        foreach(var (hex,position) in stops)
            brush.GradientStops.Add(new((Color)ColorConverter.ConvertFromString(hex),position));
        brush.Freeze();
        return brush;
    }
    internal static readonly Brush Edge=Finish(("#8CFFFFFF",0),("#2AFFFFFF",.35),("#18FFFFFF",.78),("#43FFFFFF",1));
    static readonly Brush plum=Finish(("#ED483341",0),("#E52C202E",.32),("#E714101B",1));
    public static Brush Surface=>plum;
    // Opaque bases keep the underlying page from showing through a dialog or a menu.
    public static Brush Backdrop {get;}=Finish(("#25171F",0),("#141017",.29),("#100E15",.78),("#1C1626",1));
    public static Brush Popup {get;}=Finish(("#392934",0),("#251C29",.34),("#19151F",1));
    public static Brush Card {get;}=Finish(("#AB443340",0),("#A5302432",.30),("#B4211B28",1));
    public static Brush Inset {get;}=Finish(("#1FFFFFFF",0),("#0FFFFFFF",.65),("#11E8D8FF",1));
    public static Brush Field {get;}=Finish(("#8C150E19",0),("#55211B2B",1));
    public static Brush Line {get;}=Finish(("#50FFFFFF",0),("#18FFFFFF",.45),("#29FFFFFF",1));
    public static Brush Selected {get;}=Finish(("#665E253B",0),("#843C192B",1));
    public static Brush Navigation {get;}=NavigationFill();
    static Brush NavigationFill()
    {
        var fill=new LinearGradientBrush{
            StartPoint=new(0,0),EndPoint=new(1,.75),
            GradientStops={new(Color.FromArgb(113,234,66,108),0),new(Color.FromArgb(75,170,45,84),.54),
                new(Color.FromArgb(28,255,219,242),1)}};
        fill.Freeze();
        return fill;
    }
    public static Brush Rim=>Edge;
    internal static Border Group(UIElement content)
    {
        var frame=Panel(content,new(12,10,12,12),18);
        frame.Background=Card;
        frame.Margin=new(4,4,4,10);
        return frame;
    }
    internal static void Style(Border frame,double radius=16)
    {
        frame.Background=Surface;
        frame.BorderBrush=Edge;
        frame.BorderThickness=new(1);
        frame.CornerRadius=new(radius);
        frame.MouseMove-=Reflect;
        frame.MouseMove+=Reflect;
        frame.MouseLeave-=Rest;
        frame.MouseLeave+=Rest;
    }
    static void Rest(object sender,System.Windows.Input.MouseEventArgs e)
    {
        if(sender is Border {BorderBrush:RadialGradientBrush} frame)frame.BorderBrush=Edge;
    }
    static void Reflect(object sender,System.Windows.Input.MouseEventArgs e)
    {
        if(!SystemParameters.ClientAreaAnimation||sender is not Border frame||frame.ActualWidth<1||frame.ActualHeight<1)return;
        if(frame.BorderBrush is not RadialGradientBrush rim)
        {
            if(frame.BorderBrush!=Edge)return;
            frame.BorderBrush=rim=new RadialGradientBrush(Color.FromArgb(185,255,255,255),Color.FromArgb(38,255,255,255))
                {MappingMode=BrushMappingMode.Absolute,RadiusX=180,RadiusY=180};
        }
        var p=e.GetPosition(frame);
        if((rim.Center-p).LengthSquared>16)rim.Center=rim.GradientOrigin=p;
    }
    internal static Border Panel(UIElement content,Thickness padding,double radius=16)
    {
        var panel=new Border{Child=content,Padding=padding};
        Style(panel,radius);
        return panel;
    }
}
