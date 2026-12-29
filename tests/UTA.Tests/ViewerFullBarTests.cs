using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using UTA.Ui;
using UTA.Ui.Edit;

namespace UTA.Tests;

/// <summary>Full screen keeps the player's top bar (Share, Edit, the star, Delete): over the picture, with the controls (2026-11-14).</summary>
public static class ViewerFullBarTests
{
    internal static VideoViewer Opened()
    {
        if (Application.Current == null)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Resources.MergedDictionaries.Add((ResourceDictionary)Application.LoadComponent(new Uri("/UTA;component/Ui/Theme.xaml", UriKind.Relative)));
        }
        var viewer = new VideoViewer();
        viewer.Show(new ClipItem
        {
            Path = @"C:\kairos-test\Valorant\Valorant 2026-10-01 12-00-00.mp4", Name = "Valorant 2026-10-01 12-00-00", App = "Valorant",
            Time = new DateTime(2026, 10, 1, 12, 0, 0), Size = 80_000_000,
        });
        return viewer;
    }

    static void Pump(TimeSpan time)
    {
        var frame = new DispatcherFrame();
        var stop = new DispatcherTimer { Interval = time };
        stop.Tick += (_, _) =>
        {
            stop.Stop();
            frame.Continue = false;
        };
        stop.Start();
        Dispatcher.PushFrame(frame);
    }

    /// <summary>The motion's two steps, as FullScreenMotion runs them: the size changes under its cover, then it ends.</summary>
    static void Full(VideoViewer viewer, bool full)
    {
        ((IFullScreenStage)viewer).Jump(full);
        ((IFullScreenStage)viewer).Done();
    }

    /// <summary>Springs at their end at once (and back as they were after).</summary>
    static void Instant(Action test)
    {
        bool was = Spring.Immediate;
        Spring.Immediate = true;
        try
        {
            test();
        }
        finally
        {
            Spring.Immediate = was;
        }
    }

    [Test]
    public static void Clip_arrows_flank_the_play_mark() => TestKit.OnSta(() => Instant(() =>
    {
        var viewer = Opened();
        viewer.PreviousEdge.Visibility = viewer.NextEdge.Visibility = Visibility.Visible;
        viewer.Video.Source = new System.Windows.Media.DrawingImage(new System.Windows.Media.GeometryDrawing(
            System.Windows.Media.Brushes.DarkSlateGray, null, new System.Windows.Media.RectangleGeometry(new Rect(0, 0, 1920, 1080))));
        Full(viewer, true);
        viewer.PlayMark.Visibility = Visibility.Visible;
        foreach (var size in new[] { new Size(800, 340), new Size(1920, 1080) })
        {
            viewer.Measure(size);
            viewer.Arrange(new Rect(size));
            viewer.UpdateLayout();
            double Center(FrameworkElement el) => el.TranslatePoint(new Point(el.ActualWidth / 2, el.ActualHeight / 2), viewer).X;
            double left = Center(viewer.SidePrevious), right = Center(viewer.SideNext);
            Assert.Near(Center(viewer.PlayMark), (left + right) / 2, 1, "balanced around play");
            double gutter = (size.Width - viewer.Frame.ActualWidth) / 2;
            Assert.Near(gutter >= 50 ? gutter / 2 : 37, Math.Min(left, right), 1, "in side space or near edge");
            Assert.True(viewer.SideNavigation.TranslatePoint(new Point(0, viewer.SideNavigation.ActualHeight),viewer).Y
                < viewer.Bar.TranslatePoint(new Point(), viewer).Y, "clear of the seek bar");
            if (Environment.GetEnvironmentVariable("UTA_ARROW_PREVIEW") is {} folder && size.Width == 800)
            {
                foreach (var state in new[]{"paused","playing"})
                {
                    viewer.PlayMark.Visibility = state=="paused"?Visibility.Visible:Visibility.Collapsed;
                    viewer.UpdateLayout();
                    var image = new System.Windows.Media.Imaging.RenderTargetBitmap(800,340,96,96,System.Windows.Media.PixelFormats.Pbgra32);
                    image.Render(viewer);
                    var png = new System.Windows.Media.Imaging.PngBitmapEncoder();
                    png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(image));
                    using var file = File.Create(Path.Combine(folder,state+".png"));
                    png.Save(file);
                }
                viewer.PlayMark.Visibility = Visibility.Visible;
            }
        }
    }));

    [Test]
    public static void Side_arrows_step_between_clips_without_leaving_full_screen() => TestKit.OnSta(() => Instant(() =>
    {
        var viewer = Opened();
        ClipItem Clip(string name) => new() { Name = name, Path = @"C:\kairos-test\" + name + ".mp4",
            App = "Test", Time = DateTime.Today, Size = 100 };
        var first = Clip("First");
        var second = Clip("Second");
        viewer.Neighbor = (clip, step) => clip == first && step == 1 ? second : clip == second && step == -1 ? first : null;
        viewer.Show(first);
        Full(viewer, true);
        Assert.Equal(Visibility.Collapsed, viewer.PreviousEdge.Visibility);
        Assert.Equal(Visibility.Visible, viewer.NextEdge.Visibility);
        viewer.SideNext.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(second.TitleText, viewer.Heading.Text);
        Assert.Equal(Visibility.Collapsed, viewer.NextEdge.Visibility);
        Assert.Equal(Visibility.Visible, viewer.PreviousEdge.Visibility);
        viewer.SidePrevious.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(first.TitleText, viewer.Heading.Text);
        Assert.True(viewer.IsFull && !viewer.TopBarShown, "no header after switching clips");
    }));

    [Test]
    public static void Full_screen_never_shows_the_header() => TestKit.OnSta(() => Instant(() =>
    {
        var viewer = Opened();
        Full(viewer, true);
        Assert.True(!viewer.TopBarShown && viewer.TopBar.Visibility == Visibility.Collapsed, "no header with controls visible");
        Pump(TimeSpan.FromSeconds(3.2)); // the mouse still: the controls go
        Assert.True(!viewer.TopBarShown, "gone with the controls");
    }));

    [Test]
    public static void The_top_bar_waits_for_the_full_screen_motion_to_end() => TestKit.OnSta(() => Instant(() =>
    {
        var viewer = Opened();
        ((IFullScreenStage)viewer).Jump(true);
        Assert.True(viewer.TopBar.Visibility != Visibility.Visible, "not at the top of the screen while the picture still grows (review 2026-11-14)");
        ((IFullScreenStage)viewer).Done();
        Assert.True(!viewer.TopBarShown, "still hidden when transition completes");
    }));

    [Test]
    public static void Leaving_full_screen_brings_the_top_bar_back() => TestKit.OnSta(() => Instant(() =>
    {
        var viewer = Opened();
        Full(viewer, true);
        Pump(TimeSpan.FromSeconds(3.2)); // gone with the controls
        Full(viewer, false);
        Assert.True(viewer.TopBarShown && viewer.TopBar.Opacity >= 1, "back in its strip above the picture, whole and clickable (review 2026-11-14: its fade checked)");
        Assert.Equal(new VideoViewer().TopBar.Margin, viewer.TopBar.Margin, "its place beside the window's buttons, as the page has it");
    }));

    [Test]
    public static void Back_in_full_screen_leaves_full_screen() => TestKit.OnSta(() =>
    {
        var viewer = Opened();
        Full(viewer, true);
        viewer.CloseButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.True(viewer.IsOpen && !viewer.IsFull, "full screen left, the clip still open");
    });
}
