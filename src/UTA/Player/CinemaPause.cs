using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UTA.Ui;

namespace UTA.Player;

public partial class PlayerWindow
{
    GlassLayer? pauseLayer;
    PauseCard? pauseCard;
    bool showingPause;

    internal static string RemainingTime(double duration,double position)
    {
        if(!double.IsFinite(duration)||!double.IsFinite(position)||duration<=0)return "";
        var seconds=(long)Math.Ceiling(Math.Clamp(duration-position,0,duration));
        return seconds>=3600?$"{seconds/3600}:{seconds/60%60:00}:{seconds%60:00}":$"{seconds/60:00}:{seconds%60:00}";
    }

    // A small click-through layer leaves the frame, subtitles and native video input intact.
    void SyncPause(bool active)
    {
        if(!active||mini||!floating||opening||dragging||Side.Visibility==Visibility.Visible||
            Credits.Visibility==Visibility.Visible||TopBar.Visibility!=Visibility.Visible||
            state is not {Paused:true,Path.Length:>0} s)
        {
            if(showingPause)
            {
                pauseLayer?.Show(false);
                SharedTitle.Opacity=1;
                showingPause=false;
            }
            return;
        }
        pauseCard??=new PauseCard();
        pauseLayer??=new GlassLayer(Shell,pauseCard,passThrough:true);
        pauseCard.Display(FileTitle.Text,EpisodeCaption.Visibility==Visibility.Visible?EpisodeTitle.Text:"",
            s.Duration,s.Time,prefs.Arabic);
        double width=Math.Clamp(Shell.ActualWidth*.42,392,560);
        pauseLayer.Place(prefs.Arabic?Shell.ActualWidth-width-24:24,72,width,124);
        if(showingPause)return;
        showingPause=true;
        SharedTitle.Opacity=0;
        pauseLayer.Show(true);
        Reveal(pauseCard);
    }

    internal sealed class PauseCard : Border
    {
        readonly TextBlock title=new(){FontWeight=FontWeights.SemiBold,FontSize=27,Foreground=Brushes.White,
            TextTrimming=TextTrimming.CharacterEllipsis,Margin=new(0,8,0,14)};
        readonly TextBlock status=new(){FontSize=12,FontWeight=FontWeights.Bold,Foreground=Brush("#FF98AF"),
            Margin=new(6,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        readonly TextBlock episode=new(){FontSize=14,Foreground=Brush("#F1E8F3"),FontWeight=FontWeights.SemiBold,
            Margin=new(15,0,8,0),TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
        readonly TextBlock left=new(){FontSize=13,Foreground=Brush("#E1D8E2"),VerticalAlignment=VerticalAlignment.Center};
        readonly ScaleTransform fill=new(0,1);
        (string,string,double,double,bool)? last;

        internal PauseCard()
        {
            CornerRadius=new(18);
            BorderBrush=Glass.Edge;
            BorderThickness=new(1);
            Padding=new(21,15,21,15);
            Background=new LinearGradientBrush(Color.FromArgb(230,61,30,46),Color.FromArgb(222,14,12,20),29)
                {GradientStops={new(Color.FromArgb(223,26,20,32),.5)}};
            var head=new DockPanel();
            var label=new StackPanel{Orientation=Orientation.Horizontal,Children={
                new PhIcon{Kind="pause",Size=16,Foreground=Brush("#FF597A"),VerticalAlignment=VerticalAlignment.Center},status}};
            DockPanel.SetDock(left,Dock.Right);
            head.Children.Add(left);
            head.Children.Add(label);
            head.Children.Add(episode);
            var track=new Border{Height=4,CornerRadius=new(2),Background=Brush("#40FFFFFF"),
                Child=new Border{CornerRadius=new(2),Background=Brush("#FF5474"),RenderTransform=fill}};
            Child=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Children={head,title,track}};
        }

        internal void Display(string name,string slot,double duration,double time,bool arabic)
        {
            var data=(name,slot,duration,time,arabic);
            if(last==data)return;
            last=data;
            FlowDirection=arabic?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
            status.Text=arabic?"متوقف مؤقتًا":"PAUSED";
            title.Text=name;
            episode.Text=slot;
            var remaining=RemainingTime(duration,time);
            left.Text=remaining==""?"":arabic?$"المتبقي  \u200e{remaining}":$"{remaining} left";
            fill.ScaleX=remaining==""?0:Math.Clamp(time/duration,0,1);
        }
    }
}
