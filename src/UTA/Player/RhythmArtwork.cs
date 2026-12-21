using System.Windows;
using System.Windows.Media;

namespace UTA.Player;

public partial class PlayerWindow
{
    // A static score of fine curves. No animation clock or render loop during playback.
    internal void RefreshTheme()
    {
        Ui.Genesis.ApplyPlayer(Resources);
        Rhythm.Source=RhythmArtwork();
    }
    static DrawingImage RhythmArtwork()
    {
        var drawing=new DrawingGroup{ClipGeometry=new RectangleGeometry(new Rect(0,0,1440,800))};
        using(var dc=drawing.Open())
        {
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,1440,800));
            for(int i=0;i<=42;i++)
            {
                double t=i/42d;
                var path=new StreamGeometry();
                using(var g=path.Open())
                {
                    g.BeginFigure(new(-40,180+400*t),false,false);
                    g.BezierTo(new(260,100-170*t),new(268,680+170*t),new(728,658+80*t),true,true);
                    g.BezierTo(new(1160,633-50*t),new(1120,112+570*t),new(1480,110+190*t),true,true);
                }
                var colors=new LinearGradientBrush{StartPoint=new(0,.5),EndPoint=new(1,.5)};
                byte alpha=(byte)(30+75*Math.Pow(1-t,2));
                colors.GradientStops.Add(new(Ui.Genesis.Enabled?Color.FromArgb(alpha,255,75,110):Color.FromArgb(alpha,94,245,186),0));
                colors.GradientStops.Add(new(Ui.Genesis.Enabled?Color.FromArgb(9,246,128,165):Color.FromArgb(9,35,138,151),.36));
                colors.GradientStops.Add(new(Ui.Genesis.Enabled?Color.FromArgb(18,208,185,255):Color.FromArgb(18,38,160,160),.63));
                colors.GradientStops.Add(new(Ui.Genesis.Enabled?Color.FromArgb(alpha,255,246,255):Color.FromArgb(alpha,102,243,187),1));
                dc.DrawGeometry(null,new Pen(colors,i==0?1.8:.85),path);
            }
        }
        var art=new DrawingImage(drawing);art.Freeze();return art;
    }
}
