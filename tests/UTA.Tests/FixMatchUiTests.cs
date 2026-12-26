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
            var rememberSwitch = Descendants<CheckBox>(hub.FixBody).Single(c => Equals(c.Content, "Save encrypted for this Windows account"));
            Assert.True(rememberSwitch.Style == (Style)w.FindResource("PreferenceSwitch"), "TMDB remember toggle uses PreferenceSwitch");

            // Backup settings: Export ZIP is an outlined icon action beside Restore after closing.
            hub.OpenSettingsGroup(9);
            var backupButtons = Descendants<Button>(hub.FixBody).ToArray();
            var exportBtn = backupButtons.Single(b => b.Content is StackPanel sp && sp.Children.OfType<TextBlock>().Any(t => t.Text == "Export ZIP"));
            var restoreBtn = backupButtons.Single(b => b.Content is StackPanel sp && sp.Children.OfType<TextBlock>().Any(t => t.Text == "Restore after closing"));
            Assert.Equal("export", ((StackPanel)exportBtn.Content).Children.OfType<PhIcon>().Single().Kind, "Export ZIP icon");
            Assert.True(exportBtn.BorderThickness.Left >= 1 && exportBtn.Background is SolidColorBrush exBg && exBg.Color != accent.Color, "Export ZIP is outlined");
            Assert.Equal("clock-counter-clockwise", ((StackPanel)restoreBtn.Content).Children.OfType<PhIcon>().Single().Kind, "Restore icon");

            // Library search placeholder, clear button, FocusSearch and EscapeSearch.
            hub.Open("all");
            Assert.Equal(Visibility.Visible, hub.SearchPlaceholder.Visibility, "Placeholder visible when search empty");
            Assert.Equal(Visibility.Collapsed, hub.SearchClearButton.Visibility, "Clear button hidden when search empty");
            Assert.True(hub.FocusSearch(), "FocusSearch activates search box");
            hub.SearchInput.Text = "Haikyuu";
            Assert.Equal(Visibility.Collapsed, hub.SearchPlaceholder.Visibility, "Placeholder hidden when typing");
            Assert.Equal(Visibility.Visible, hub.SearchClearButton.Visibility, "Clear button visible when typing");
            hub.SearchClearButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("", hub.SearchInput.Text, "Clear button empties search");
            Assert.Equal(Visibility.Visible, hub.SearchPlaceholder.Visibility, "Placeholder returns after clear");

            // Empty player title is localized.
            Assert.Equal("Player", w.FileTitle.Text, "English empty player title");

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

                hub.OpenSettingsGroup(9);
                ShotWindow(w, output, "backup-settings-genesis-en");

                pinnedDialog.Left = -10000; pinnedDialog.Top = -10000; pinnedDialog.ShowActivated = false; pinnedDialog.ShowInTaskbar = false;
                pinnedDialog.Show();
                ShotWindow(pinnedDialog, output, "match-dialog-pinned-en");

                hub.Open("all");
                hub.Fix(sample);
                ShotWindow(w, output, "fix-match-cleaned-genesis-en");

                w.Section("lang");
                hub.Open("all");
                Assert.Equal("المشغّل", w.FileTitle.Text, "Arabic empty player title");
                Genesis.Select(true);
                hub.OpenEdit(sample);
                ShotWindow(w, output, "edit-title-cleaned-genesis-ar");

                hub.Open("all");
                hub.Fix(sample);
            }

            renameDialog.Close();
            clearBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            pinnedDialog.Close();
            using (var verify = new Catalog(LocalFiles.Root))
            {
                var after = verify.For(key);
                Assert.True(after.Pinned == null && after.Favorite, "Clear match unpinned while keeping Favorite");
            }

            // Simplified Tracks & Subtitle style panes.
            if (w.PrefsForTest.Arabic) w.Section("lang");
            hub.Hide();
            w.Width = 1120;
            w.Height = 760;
            w.OpenSidePaneForTest("tracks");
            var size125 = Descendants<Button>(w.SidePaneForTest).Single(b => Equals(b.Content, "125%"));
            size125.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(1.25, w.PrefsForTest.SubtitleScale ?? 0, "125% preset sets SubtitleScale");

            var moveUp = Descendants<Button>(w.SidePaneForTest).Single(b => Equals(b.Content, "↑  Up"));
            moveUp.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(95.0, w.PrefsForTest.SubtitlePosition ?? 0, "Up button shifts SubtitlePosition by -5");
            Assert.Equal("force", w.PrefsForTest.AssOverride, "Moving position auto-enables force override");

            Assert.True(Descendants<Button>(w.SidePaneForTest).Any(b => Equals(b.Content, "+ Subtitle")), "Compact + Subtitle button");
            Assert.True(Descendants<Button>(w.SidePaneForTest).Any(b => Equals(b.Content, "+ Audio")), "Compact + Audio button");
            var timingExpander = Descendants<Expander>(w.SidePaneForTest).Single(e => Equals(e.Header, "Timing & delay"));
            Assert.True(!timingExpander.IsExpanded, "Timing & delay expander collapsed by default");

            // Active panel icon is highlighted in top bar.
            var ccBtn = Descendants<Button>(w.Actions).Single(b => b.Content is PhIcon { Kind: "closed-captioning" });
            Assert.True(ccBtn.Background is SolidColorBrush ccBg && ccBg.Opacity > 0 && ccBg.Color.A > 0, "Active pane button highlighted");

            w.OpenSidePaneForTest("subtitles");
            var customToggle = Descendants<CheckBox>(w.SidePaneForTest).Single(c => Equals(c.Content, "Custom subtitle style"));
            customToggle.IsChecked = false;
            customToggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Assert.Equal("no", w.PrefsForTest.AssOverride, "Turning off Custom subtitle style sets no");

            customToggle = Descendants<CheckBox>(w.SidePaneForTest).Single(c => Equals(c.Content, "Custom subtitle style"));
            customToggle.IsChecked = true;
            customToggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Assert.Equal("force", w.PrefsForTest.AssOverride, "Enabling Custom subtitle style sets force");

            var ignoreFormatting = Descendants<CheckBox>(w.SidePaneForTest).Single(c => Equals(c.Content, "Ignore file formatting"));
            ignoreFormatting.IsChecked = true;
            ignoreFormatting.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Assert.Equal("strip", w.PrefsForTest.AssOverride, "Ignore file formatting sets strip");

            var yellowBtn = Descendants<Button>(w.SidePaneForTest).Single(b => Equals(b.ToolTip, "#FFE066"));
            yellowBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("#FFE066", w.PrefsForTest.Color, "Yellow swatch sets subtitle color");

            var darkBgBtn = Descendants<Button>(w.SidePaneForTest).Single(b => Equals(b.Content, "Dark"));
            darkBgBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("#B3000000", w.PrefsForTest.Background, "Dark preset sets subtitle background");

            var boldToggle = Descendants<CheckBox>(w.SidePaneForTest).Single(c => Equals(c.Content, "Bold text"));
            boldToggle.IsChecked = true;
            boldToggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Assert.True(w.PrefsForTest.SubtitleBold, "Bold toggle sets SubtitleBold");

            var langExpander = Descendants<Expander>(w.SidePaneForTest).Single(e => Equals(e.Header, "Languages & folder"));
            Assert.True(!langExpander.IsExpanded, "Languages & folder expander collapsed by default");

            if (!string.IsNullOrEmpty(output))
            {
                Directory.CreateDirectory(output);
                w.Section("lang");
                Genesis.Select(true);
                w.RefreshTheme();
                w.OpenSidePaneForTest("subtitles");
                w.OpenSidePaneForTest("subtitles");
                ShotWindow(w, output, "player-subtitles-genesis-ar");

                w.OpenSidePaneForTest("tracks");
                ShotWindow(w, output, "player-tracks-genesis-ar");

                w.Section("lang");
                w.OpenSidePaneForTest("subtitles");
            }

            var resetStyleBtn = Descendants<Button>(w.SidePaneForTest).Single(b => b.Content is TextBlock tb && tb.Text == "Reset subtitle style");
            resetStyleBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal("no", w.PrefsForTest.AssOverride, "Reset restores AssOverride");
            Assert.Equal(1.0, w.PrefsForTest.SubtitleScale ?? 0, "Reset restores SubtitleScale");
            Assert.Equal(100.0, w.PrefsForTest.SubtitlePosition ?? 0, "Reset restores SubtitlePosition");
            Assert.True(!w.PrefsForTest.SubtitleBold, "Reset restores SubtitleBold");
            Assert.Equal("", w.PrefsForTest.Color, "Reset clears Color");
            Assert.Equal("", w.PrefsForTest.Background, "Reset clears Background");
        }
        finally
        {
            Genesis.Select(wasGenesis);
            w.Close();
        }
    });
}
