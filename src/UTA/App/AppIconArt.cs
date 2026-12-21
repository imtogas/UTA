using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using UTA.Settings;

namespace UTA.App;

/// <summary>
/// UTA artwork, shared with the executable. The ring remains a capture status indicator.
/// </summary>
public static class AppIconArt
{
    public static readonly int[] Sizes = [16, 24, 32, 48, 64, 128, 256];

    /// <summary>
    /// The ring's arcs (start, sweep; degrees clockwise from 3 o'clock), measured from the logo in the window's sidebar
    /// (an 18 px circle with StrokeDashArray "6 1.4"), so the icons look the same.
    /// </summary>
    static readonly (float Start, float Sweep)[] Arcs = [(354.5f, 101.5f), (118.5f, 95.5f), (236.5f, 95.5f)];

    /// <summary>The ring, its centre line on <paramref name="box"/>.</summary>
    public static void DrawRing(Graphics g, Pen pen, RectangleF box)
    {
        foreach (var (start, sweep) in Arcs)
            g.DrawArc(pen, box, start, sweep);
    }

    static Stream Asset(string name) => typeof(AppIconArt).Assembly.GetManifestResourceStream("Brand."+name)
        ?? throw new InvalidDataException(name);

    public static void DrawMark(Graphics g, Color color, RectangleF box, bool genesis=false)
    {
        using var bytes = Asset("UTA-Mark.png");
        using var image = new Bitmap(bytes);
        var state = g.Save();
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        if(genesis)
        {
            // Tint only the small loading mark. Preserve the original two lobes and alpha.
            int side=Math.Clamp((int)Math.Ceiling(box.Width),30,128);
            using var mark=new Bitmap(image,side,side);
            for(int y=0;y<side;y++)
                for(int x=0;x<side;x++)
                {
                    var pixel=mark.GetPixel(x,y);
                    mark.SetPixel(x,y,Color.FromArgb(pixel.A,pixel.G>213?Color.FromArgb(244,63,94):Color.White));
                }
            g.DrawImage(mark,box);
        }
        else g.DrawImage(image, box);
        g.Restore(state);
    }

    public static Bitmap Draw(int size, uint accent)
    {
        using var bytes = Asset("UTA.ico");
        using var ico = new Icon(bytes, size, size);
        return ico.ToBitmap();
    }

    public static byte[] Ico(uint accent = ThemeColors.Brand)
    {
        using var bytes = Asset("UTA.ico");
        using var buffer = new MemoryStream();
        bytes.CopyTo(buffer);
        return buffer.ToArray();
    }
}
