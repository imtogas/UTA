using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using UTA.Library;
using UTA.Player;
using UTA.Ui;

namespace UTA.Tests;

public static class FixMatchUiTests
{
    [Test]
    public static void Search_metadata_button_is_styled_as_action_not_selected_option() => TestKit.OnSta(() =>
    {
        Assert.True(UTA.Settings.SettingsStore.OwnDataFolder, "Needs isolated data");
        if (Application.Current == null)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
#pragma warning disable WPF0001
            app.ThemeMode = ThemeMode.Dark;
#pragma warning restore WPF0001
        }
        bool wasGenesis = Genesis.Enabled;
        var w = new PlayerWindow(["--library"])
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -10000,
            Top = -10000,
            Width = 960,
            Height = 700,
            ShowActivated = false,
            ShowInTaskbar = false,
        };
        try
        {
            w.Show();
            var hub = w.Shell.Children.OfType<Hub>().Single();
            if (hub.Content is Border { Child: FrameworkElement root } && root.FlowDirection == FlowDirection.RightToLeft)
            {
                w.Section("lang");
                hub.Open();
            }

            Asset[] sample =
            [
                new(@"C:\example\Example - Episode 1.mkv", @"C:\example", "anime", 1, 1, DateTime.UtcNow, new MediaName("Example", 2014, 1, 1, 1, "", "", "", "")),
                new(@"C:\example\Example - Episode 2.mkv", @"C:\example", "anime", 1, 1, DateTime.UtcNow, new MediaName("Example", 2014, 1, 2, 2, "", "", "", "")),
                new(@"C:\example\Example - Episode 3.mkv", @"C:\example", "anime", 1, 1, DateTime.UtcNow, new MediaName("Example", 2014, 1, 3, 3, "", "", "", "")),
            ];

            static void Pump(int ms)
            {
                var frame = new DispatcherFrame();
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
                timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
                timer.Start();
                Dispatcher.PushFrame(frame);
            }

            static IEnumerable<T> Descendants<T>(DependencyObject node) where T : DependencyObject
            {
                if (node is Panel panel)
                    foreach (UIElement child in panel.Children)
                    {
                        if (child is T found) yield return found;
                        foreach (var nested in Descendants<T>(child)) yield return nested;
                    }
                else if (node is Decorator { Child: not null } decorator)
                {
                    if (decorator.Child is T found) yield return found;
                    foreach (var nested in Descendants<T>(decorator.Child)) yield return nested;
                }
                else if (node is ContentControl { Content: DependencyObject content })
                {
                    if (content is T found) yield return found;
                    foreach (var nested in Descendants<T>(content)) yield return nested;
                }
            }

            void ShotWindow(Window target, string folder, string name)
            {
                Pump(150);
                target.UpdateLayout();
                var bmp = new RenderTargetBitmap((int)Math.Ceiling(target.ActualWidth), (int)Math.Ceiling(target.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                bmp.Render(target);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bmp));
                using var file = File.Create(Path.Combine(folder, name + ".png"));
                png.Save(file);
            }

            Genesis.Select(false);
            hub.Fix(sample);
            var rows = hub.FixBody.Children.OfType<WrapPanel>().ToArray();
            Assert.True(rows.Length >= 3, "Expected back, metadata actions, and media type rows");
            Assert.Equal(1, rows[0].Children.OfType<Button>().Count(), "Back button alone on first row");

            var metaButtons = rows[1].Children.OfType<Button>().ToArray();
            Assert.Equal(3, metaButtons.Length, "Three metadata action buttons");
            string[] expectedIcons = ["magnifying-glass", "arrows-clockwise", "pencil-simple"];
            for (int i = 0; i < expectedIcons.Length; i++)
            {
                var icon = ((StackPanel)metaButtons[i].Content).Children.OfType<PhIcon>().Single();
                Assert.Equal(expectedIcons[i], icon.Kind, $"Icon for metadata button {i}");
            }

            var accent = Genesis.Brush("#65DFB2");
            var searchBtn = metaButtons[0];
            Assert.True(searchBtn.BorderThickness.Left >= 1, "Search Metadata should have an outline border");
            Assert.True(searchBtn.BorderBrush is SolidColorBrush borderBrush && borderBrush.Color == accent.Color, "Search Metadata border uses accent color");
            Assert.True(searchBtn.Background is SolidColorBrush bgBrush && bgBrush.Color != accent.Color, "Search Metadata must not be solid-filled like a selected option");

            var typeButtons = rows[2].Children.OfType<Button>().ToArray();
            var animeBtn = typeButtons.Single(b => Equals(b.Content, "Anime"));
            Assert.True(animeBtn.Background is SolidColorBrush animeBg && animeBg.Color == accent.Color, "Selected media type stays solid-filled with accent color");

            // Metadata settings: Fetch missing posters is an outlined icon action beside Refresh all metadata.
            hub.OpenSettingsGroup(3);
            var settingsButtons = Descendants<Button>(hub.FixBody).ToArray();
            var fetchMissing = settingsButtons.Single(b => b.Content is StackPanel sp && sp.Children.OfType<TextBlock>().Any(t => t.Text == "Fetch missing posters"));
            var refreshAll = settingsButtons.Single(b => b.Content is StackPanel sp && sp.Children.OfType<TextBlock>().Any(t => t.Text == "Refresh all metadata"));
            Assert.Equal("image", ((StackPanel)fetchMissing.Content).Children.OfType<PhIcon>().Single().Kind, "Fetch missing posters icon");
            Assert.True(fetchMissing.BorderThickness.Left >= 1 && fetchMissing.Background is SolidColorBrush fmBg && fmBg.Color != accent.Color, "Fetch missing posters is outlined, not solid");
            Assert.Equal("arrows-clockwise", ((StackPanel)refreshAll.Content).Children.OfType<PhIcon>().Single().Kind, "Refresh all metadata icon");

            // Details back arrow mirrors in RTL.
            hub.OpenDetails(sample);
            var backArrow = Descendants<PhIcon>(hub.FixBody).First(i => i.Kind == "arrow-left");
            Assert.True(backArrow.Mirrors, "Details back arrow must mirror in RTL");

            // MatchWindow: Clear match only appears when pinned and clears the pin on click.
            var key = sample[0].Show;
            var unpinnedDialog = hub.MatchWindow(sample);
            Assert.True(!Descendants<Button>(unpinnedDialog).Any(b => Equals(b.Content, "Clear match")), "No Clear match when unpinned");
            unpinnedDialog.Close();

            using (var db = new Catalog(LocalFiles.Root))
                db.Put(key, new Work { Pinned = new("Kitsu", 8133, "Haikyuu!!", "2014", "") { Count = 25 }, Favorite = true });

            var pinnedDialog = hub.MatchWindow(sample);
            var clearBtn = Descendants<Button>(pinnedDialog).Single(b => Equals(b.Content, "Clear match"));

            // RenameWindow: Multi-select uses PreferenceSwitch style.
            var renameDialog = hub.RenameWindow(sample);
            var multiSwitch = Descendants<CheckBox>(renameDialog).Single();
            Assert.True(multiSwitch.Style != null && multiSwitch.Style == (Style)renameDialog.FindResource("PreferenceSwitch"), "Rename multi-select uses PreferenceSwitch");

            string? output = Environment.GetEnvironmentVariable("UTA_FIX_MATCH_PREVIEW");
            if (!string.IsNullOrEmpty(output))
            {
                Directory.CreateDirectory(output);

                Genesis.Select(true);
                hub.OpenSettingsGroup(3);
                ShotWindow(w, output, "metadata-settings-genesis-en");

                pinnedDialog.Left = -10000; pinnedDialog.Top = -10000; pinnedDialog.ShowActivated = false; pinnedDialog.ShowInTaskbar = false;
                pinnedDialog.Show();
                ShotWindow(pinnedDialog, output, "match-dialog-pinned-en");

                hub.Fix(sample);
                ShotWindow(w, output, "fix-match-genesis-en");

                w.Section("lang");
                hub.Open();
                Genesis.Select(true);
                hub.Fix(sample);
                ShotWindow(w, output, "fix-match-genesis-ar");

                var renameAr = hub.RenameWindow(sample);
                renameAr.Left = -10000; renameAr.Top = -10000; renameAr.ShowActivated = false; renameAr.ShowInTaskbar = false;
                renameAr.Show();
                var multiAr = Descendants<CheckBox>(renameAr).Single();
                multiAr.IsChecked = true;
                ShotWindow(renameAr, output, "rename-dialog-ar");
                renameAr.Close();
            }

            renameDialog.Close();
            clearBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            pinnedDialog.Close();
            using (var verify = new Catalog(LocalFiles.Root))
            {
                var after = verify.For(key);
                Assert.True(after.Pinned == null && after.Favorite, "Clear match unpinned while keeping Favorite");
            }
        }
        finally
        {
            Genesis.Select(wasGenesis);
            w.Close();
        }
    });
}
