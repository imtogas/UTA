using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using UTA.Player;

namespace UTA.Tests;

public static class SeekPopupTests
{
    [Test]
    public static void Seek_preview_stays_above_the_track_when_frames_arrive_and_the_pointer_moves()=>OnSta(()=>{
        static void Pump()
        {
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(60)};
            timer.Tick+=(_,_)=>{timer.Stop();frame.Continue=false;};
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
        var track=new Slider{Height=30,Width=510,VerticalAlignment=VerticalAlignment.Bottom,Margin=new(0,0,0,15)};
        var host=new Window{Width=560,Height=300,WindowStyle=WindowStyle.None,WindowStartupLocation=WindowStartupLocation.CenterScreen,
            AllowsTransparency=true,Background=Brushes.Transparent,Opacity=0,IsHitTestVisible=false,ShowActivated=false,ShowInTaskbar=false};
        var card=PlayerWindow.SeekCard(out var picture,out var clock,out var chapter);
        card.Opacity=0;
        picture.Visibility=Visibility.Visible;
        clock.Text="00:25";
        var stamp=PlayerWindow.SeekPopup(track,card);
        var floating=new Popup{PlacementTarget=host,Placement=PlacementMode.Relative,VerticalOffset=235,
            AllowsTransparency=true,StaysOpen=true,IsHitTestVisible=false,Child=new Grid{Opacity=0,Width=560}};
        try
        {
            host.Show();
            foreach(bool overlay in new[]{false,true})
            {
                if(overlay)
                {
                    host.Content=null;
                    ((Grid)floating.Child).Children.Add(track);
                    floating.IsOpen=true;
                }
                else host.Content=track;
                Pump();
                PlayerWindow.PositionSeekPopup(stamp,255,track.ActualWidth);
                stamp.IsOpen=true;
                Pump();
                var original=card.PointToScreen(new Point());
                var bar=track.PointToScreen(new Point());
                var bottom=card.PointToScreen(new Point(0,card.ActualHeight));
                Assert.True(bottom.Y<bar.Y-2,"Preview must not cover the seek hit area");
                foreach(double x in new[]{255d,255,255,0,130,260,295,510,510})
                {
                    picture.Background=Brushes.Navy;
                    picture.Child.Visibility=Visibility.Collapsed;
                    chapter.Visibility=chapter.IsVisible?Visibility.Collapsed:Visibility.Visible;
                    chapter.Text="فصل طويل لا يتسبب بتغيير موقع المعاينة · Long chapter title";
                    clock.Text="1:20:42";
                    PlayerWindow.PositionSeekPopup(stamp,x,track.ActualWidth);
                    Pump();
                    var point=card.PointToScreen(new Point());
                    var expected=track.PointToScreen(new Point(Math.Clamp(x-118,0,274),0));
                    Assert.Near(original.Y,point.Y,1,"Preview Y");
                    Assert.Near(expected.X,point.X,1.5,"Preview X");
                    Assert.True(card.PointToScreen(new Point(0,card.ActualHeight)).Y<bar.Y-2,"Clear of timeline");
                }
                stamp.IsOpen=false;
                Pump();
            }
        }
        finally{stamp.IsOpen=false;floating.IsOpen=false;host.Close();}
    });
}
