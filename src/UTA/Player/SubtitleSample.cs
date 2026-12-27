using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UTA.Ui;

namespace UTA.Player;

public partial class PlayerWindow
{
    SubtitleSample? sampleText;

    void AddSample(bool pin=false)
    {
        var sample=sampleText=new SubtitleSample{Height=72,ClipToBounds=true,FlowDirection=FlowDirection.LeftToRight};
        var frame=Glass.Panel(sample,new(4),12);
        frame.Background=new LinearGradientBrush(Color.FromRgb(112,53,82),
            Color.FromRgb(14,18,33),25);
        frame.ToolTip=L("معاينة تقريبية لمظهر النص. قد تستخدم الترجمة تنسيقها الخاص.",
            "Text preview. Embedded styles may differ.");
        if(pin&&embeddedSettings==null)
        {
            SampleHost.Child=frame;
            SampleHost.Visibility=Visibility.Visible;
        }
        else SettingsTarget.Children.Add(frame);
        RefreshSample();
    }
    void RefreshSample()
    {
        sampleText?.Update(prefs,CurrentSubtitleSize());
    }
}

// Render only the short sample. No media session, fonts download or video frame is needed.
internal sealed class SubtitleSample : FrameworkElement
{
    Typeface face=new("Segoe UI");
    Brush ink=Brushes.White,box=Brushes.Transparent;
    double outline;
    internal double Scale {get;private set;}
    bool arabic;

    internal void Update(PlayerPrefs prefs,double scale)
    {
        arabic=prefs.Arabic;
        Scale=PlayerPrefs.ClampSubtitleScale(scale);
        face=new Typeface(new FontFamily(string.IsNullOrWhiteSpace(prefs.Font)?"Segoe UI":prefs.Font),
            FontStyles.Normal,prefs.SubtitleBold?FontWeights.Bold:FontWeights.Normal,FontStretches.Normal);
        static Brush ColorBrush(string hex,Brush fallback)
        {
            if(hex.Length is not (7 or 9)||hex[0]!='#'||!uint.TryParse(hex.AsSpan(1),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out uint value))return fallback;
            return new SolidColorBrush(Color.FromArgb(hex.Length==7?(byte)255:(byte)(value>>24),(byte)(value>>16),(byte)(value>>8),(byte)value));
        }
        ink=ColorBrush(prefs.Color,Brushes.White);
        box=ColorBrush(prefs.Background,Brushes.Transparent);
        outline=double.TryParse(prefs.Outline,CultureInfo.InvariantCulture,out var n)&&double.IsFinite(n)?Math.Clamp(n,0,6):1.65;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if(ActualWidth<10||Scale<=0)return;
        double size=18*Scale;
        var text=new FormattedText(arabic?"لكل لحظة إيقاع":"Every moment",CultureInfo.CurrentUICulture,
            arabic?FlowDirection.RightToLeft:FlowDirection.LeftToRight,face,size,ink,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var shape=text.BuildGeometry(new Point());
        var bounds=shape.Bounds;
        if(bounds.IsEmpty)return;
        double zoom=Math.Min(1,Math.Min((ActualWidth-18)/bounds.Width,(ActualHeight-16)/bounds.Height));
        if(zoom<=0)return;
        dc.PushTransform(new TranslateTransform(ActualWidth/2,ActualHeight/2));
        dc.PushTransform(new ScaleTransform(zoom,zoom));
        dc.PushTransform(new TranslateTransform(-bounds.X-bounds.Width/2,-bounds.Y-bounds.Height/2));
        bounds.Inflate(7,5);
        dc.DrawRoundedRectangle(box,null,bounds,4,4);
        if(outline>0)dc.DrawGeometry(null,new Pen(Brushes.Black,outline*Scale){LineJoin=PenLineJoin.Round},shape);
        dc.DrawGeometry(ink,null,shape);
        dc.Pop();dc.Pop();dc.Pop();
    }
}
