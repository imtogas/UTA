using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace UTA.Library;

internal sealed partial class Hub
{
    readonly StackPanel gridBody=new(){Margin=new(24,16,24,32)},detailBody=new(){Margin=new(14,4,14,20)};
    readonly ScrollViewer browseScroll=Viewport(),detailScroll=Viewport();
    readonly Grid detailVeil=new(){Visibility=Visibility.Collapsed,Background=new SolidColorBrush(Color.FromArgb(163,4,5,10))};
    Border detailFrame=null!;
    readonly Canvas hoverLayer=new(){ClipToBounds=true,FlowDirection=FlowDirection.LeftToRight};
    readonly DispatcherTimer hoverWait=new(){Interval=TimeSpan.FromMilliseconds(520)};
    Action? pendingHover;
    bool ShowingDetail=>detailVeil.Visibility==Visibility.Visible;
    StackPanel body=>ShowingDetail?detailBody:gridBody;
    ScrollViewer scroll=>ShowingDetail?detailScroll:browseScroll;
    static ScrollViewer Viewport()=>new(){HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};

    Grid CinematicStage()
    {
        var stage=new Grid();
        browseScroll.Content=gridBody;
        detailScroll.Content=detailBody;
        stage.Children.Add(browseScroll);
        var frame=detailFrame=Ui.Glass.Panel(detailScroll,new(3),20);
        frame.MaxWidth=1240;
        detailVeil.Children.Add(frame);
        stage.Children.Add(hoverLayer);
        stage.Children.Add(detailVeil);
        detailVeil.MouseLeftButtonDown+=(_,e)=>{if(e.OriginalSource==detailVeil){e.Handled=true;Back();}};
        stage.SizeChanged+=(_,_)=>{
            frame.Margin=stage.ActualWidth>900?new(32,16,32,20):new(5);
            CloseHover();
        };
        Owner.Deactivated+=(_,_)=>CloseHover();
        browseScroll.ScrollChanged+=(_,e)=>{if(e.HorizontalChange!=0||e.VerticalChange!=0)CloseHover();};
        hoverWait.Tick+=(_,_)=>{
            hoverWait.Stop();
            var action=pendingHover;pendingHover=null;
            action?.Invoke();
        };
        return stage;
    }

    void SetDetails(bool show)
    {
        if(show)detailFrame.Background=Ui.Glass.Surface;
        if(ShowingDetail==show)return;
        detailVeil.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        browseScroll.IsEnabled=!show;
        if(!show)detailBody.Children.Clear();
    }

    void CloseHover()
    {
        hoverWait.Stop();pendingHover=null;
        hoverLayer.Children.Clear();
    }

    void WirePoster(Border poster,Asset[] title)
    {
        poster.MouseEnter+=(_,_)=>{
            if(ShowingDetail||hoverLayer.Children.Count>0)return;
            hoverWait.Stop();
            pendingHover=()=>{
                if(IsVisible&&Owner.IsActive&&poster.IsVisible&&poster.IsMouseOver&&
                   Mouse.LeftButton==MouseButtonState.Released&&Mouse.RightButton==MouseButtonState.Released)
                    ShowPreview(poster,title);
            };
            hoverWait.Start();
        };
        poster.MouseLeave+=(_,_)=>{hoverWait.Stop();pendingHover=null;};
        poster.PreviewMouseDown+=(_,_)=>CloseHover();
    }

    internal void ShowPreview(Border poster,Asset[] a)
    {
        CloseHover();
        if(ShowingDetail||hoverLayer.ActualHeight<370||hoverLayer.ActualWidth<340||!IsAncestorOf(poster))return;
        var center=poster.TranslatePoint(new Point(poster.ActualWidth/2,poster.ActualHeight/2),hoverLayer);
        var stack=new StackPanel();
        var card=Ui.Glass.Panel(stack,new(10),19);
        card.FlowDirection=arabic()?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
        card.Width=Math.Min(365,hoverLayer.ActualWidth-20);
        var art=new Border{Height=126,CornerRadius=new(12),Background=poster.Background};
        stack.Children.Add(art);
        LoadCover(art,a,true);
        var meta=For(a).Data;
        var heading=T(TitleOf(a),19,"#FFFFFF",true);
        heading.TextTrimming=TextTrimming.CharacterEllipsis;heading.TextWrapping=TextWrapping.NoWrap;
        stack.Children.Add(heading);
        stack.Children.Add(T(string.Join("   ·   ",new[]{Label(a[0].Kind),meta?.Year,
            Metadata.Rating(meta?.Rating) is {} rating?"★ "+rating:null}.Where(s=>!string.IsNullOrWhiteSpace(s))),13,muted));
        if(!string.IsNullOrWhiteSpace(meta?.Description)&&hoverLayer.ActualHeight>=420)
        {
            var line=T(meta.Description,14,"#EDF5FF");
            if(!meta.Description.Any(c=>c is >= '\u0600' and <= '\u06ff'))line.FlowDirection=FlowDirection.LeftToRight;
            line.MaxHeight=60;line.TextTrimming=TextTrimming.CharacterEllipsis;
            stack.Children.Add(line);
        }
        var actions=new WrapPanel();
        actions.Children.Add(IconAction("play",InContinue(a)?L("استكمال","Resume"):L("تشغيل","Play"),()=>{CloseHover();Play(a,null);},true));
        actions.Children.Add(Btn(L("التفاصيل","Details"),()=>ShowTitle(a[0].Show)));
        actions.Children.Add(AttachTitleMenu(stack,a));
        stack.Children.Add(actions);
        card.MouseLeave+=(_,_)=>CloseHover();
        card.KeyDown+=(_,e)=>{if(e.Key==Key.Escape){CloseHover();e.Handled=true;}};
        card.PreviewMouseWheel+=(_,e)=>{
            CloseHover();
            browseScroll.ScrollToVerticalOffset(browseScroll.VerticalOffset-e.Delta);
            e.Handled=true;
        };
        art.Cursor=Cursors.Hand;
        art.MouseLeftButtonUp+=(_,e)=>{e.Handled=true;ShowTitle(a[0].Show);};
        hoverLayer.Children.Add(card);
        card.Measure(new Size(card.Width,double.PositiveInfinity));
        Canvas.SetLeft(card,Math.Clamp(center.X-card.Width/2,8,hoverLayer.ActualWidth-card.Width-8));
        Canvas.SetTop(card,Math.Clamp(center.Y-card.DesiredSize.Height/2,8,Math.Max(8,hoverLayer.ActualHeight-card.DesiredSize.Height-8)));
        Owner.Reveal(card);
    }
}
