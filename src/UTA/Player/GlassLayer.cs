using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace UTA.Player;

// Keep the strip in the logical WPF tree (styles, key routing) but paint it
// above the native video as a transparent child of the same client window.
internal sealed class GlassLayer : FrameworkElement, IDisposable
{
    readonly HwndSource source;
    readonly Grid root;
    readonly Grid shell;
    internal FrameworkElement Child {get;}
    bool shown;
    (int x,int y,int w,int h) bounds;

    internal GlassLayer(Grid shell,FrameworkElement content,bool passThrough=false)
    {
        this.shell=shell;
        var owner=(HwndSource)PresentationSource.FromVisual(shell);
        var parameters=new HwndSourceParameters("UTA controls",1,1){
            ParentWindow=owner.Handle,
            WindowStyle=0x40000000|0x04000000, // WS_CHILD | WS_CLIPSIBLINGS
            ExtendedWindowStyle=passThrough?0x20:0, // WS_EX_TRANSPARENT on the seek preview
            UsesPerPixelTransparency=true
        };
        source=new HwndSource(parameters);
        Child=content;
        root=new Grid{UseLayoutRounding=true,Children={content}};
        shell.Children.Add(this);
        AddLogicalChild(root);
        source.RootVisual=root;
    }

    Size previewSize;
    // Map between child HWNDs through the same parent, including negative desktop coordinates.
    internal void PlaceAbove(FrameworkElement track,double x)
    {
        if(previewSize.Width==0)
        {
            Child.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            previewSize=Child.DesiredSize;
        }
        var size=previewSize;
        var anchor=shell.PointFromScreen(track.PointToScreen(new Point()));
        double left=Math.Clamp(x-size.Width/2,0,Math.Max(0,track.ActualWidth-size.Width));
        Place(anchor.X+left,Math.Max(0,anchor.Y-size.Height-track.ActualHeight*.25),size.Width,size.Height);
        Show(true);
    }

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);

    internal void Place(double left,double top,double width,double height)
    {
        if(source.IsDisposed)return;
        var dpi=VisualTreeHelper.GetDpi(shell);
        var origin=shell.TranslatePoint(new Point(),(UIElement)PresentationSource.FromVisual(shell).RootVisual);
        var next=((int)Math.Round((origin.X+left)*dpi.DpiScaleX),(int)Math.Round((origin.Y+top)*dpi.DpiScaleY),
            Math.Max(1,(int)Math.Round(width*dpi.DpiScaleX)),Math.Max(1,(int)Math.Ceiling(height*dpi.DpiScaleY)));
        if(bounds==next)return;
        if(SetWindowPos(source.Handle,IntPtr.Zero,next.Item1,next.Item2,next.Item3,next.Item4,0x10))
            bounds=next; // no activation
    }

    internal void Show(bool visible)
    {
        if(source.IsDisposed||visible==shown)return;
        if(SetWindowPos(source.Handle,IntPtr.Zero,0,0,0,0,0x13u|(visible?0x40u:0x80u)))shown=visible;
    }

    public void Dispose()
    {
        if(!source.IsDisposed){source.RootVisual=null;source.Dispose();}
        RemoveLogicalChild(root);
        root.Children.Clear();
        shell.Children.Remove(this);
    }
}
