using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace UTA.Ui;

// Only the rim reacts to input. The native video surface stays independent.
internal static class Glass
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
    internal static Brush Surface=>plum;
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
