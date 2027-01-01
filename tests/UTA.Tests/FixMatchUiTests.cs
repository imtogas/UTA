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
        Assert.Equal(Color.FromRgb(255,84,116),Genesis.Brush("#65DFB2").Color,"Genesis without a theme flag");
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

            Assert.True(Descendants<Button>(w.Actions).Any(b=>Equals(b.Tag,"Close")&&b.ToolTip.ToString()!.Contains("Alt+F4")),"Window command tooltip");
            var tip=new ToolTip{Style=(Style)w.FindResource("GlassTip"),Content="Play or pause   Space",PlacementTarget=w.Shell};
            tip.IsOpen=true;
            Pump(180);
            var tipText=(ContentPresenter)tip.Template.FindName("TipText",tip);
            Assert.True(tipText.Content is DockPanel {Children.Count:2},"Keyboard shortcut is a separate chip");
            tip.IsOpen=false;
            var menu=hub.PopupMenu();
            var parent=new MenuItem{Header="Change content type",Icon=new PhIcon{Kind="stack",Size=17}};
            var checkedItem=new MenuItem{Header="Anime",IsChecked=true};
            parent.Items.Add(checkedItem);
            menu.Items.Add(parent);
            menu.PlacementTarget=w.Shell;
            menu.IsOpen=true;
            Pump(200);
            Assert.True(parent.Template.FindName("Cell",parent) is Border,"Glass menu item");
            parent.IsSubmenuOpen=true;
            Pump(180);
            Assert.True(checkedItem.Template.FindName("Check",checkedItem) is PhIcon {IsVisible:true},"Selected child in submenu");
            menu.IsOpen=false;
            Assert.True(w.HeaderChoices("more").Items.Count>=10,"Extra tools accessible");
            Assert.True(w.HeaderChoices("image").Items.Count>Picture.Presets.Length,"Quality shortcuts and details");
            foreach(bool accept in new[]{true,false})
            {
                var count=w.Shell.Children.Count;
                var dialog=WorkspaceDialog.Create(w,accept?"Clear all watch history and keep resume positions?":"مسح سجل المشاهدة مع الاحتفاظ بمواضع الاستكمال؟",!accept);
                dialog.WindowStartupLocation=WindowStartupLocation.Manual;
                dialog.Left=dialog.Top=-10000;
                Assert.True(dialog.WindowStyle==WindowStyle.None&&dialog.AllowsTransparency,"Single glass surface");
                var action=Descendants<Button>(dialog).Single(b=>accept?Equals(b.Content,"Confirm"):b.Content is PhIcon {Kind:"x"});
                dialog.ContentRendered+=(_,_)=>dialog.Dispatcher.InvokeAsync(()=>action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
                Assert.True(WorkspaceDialog.Present(dialog)==accept,"Floating dialog preserves result");
                Assert.Equal(count,w.Shell.Children.Count,"Shade removed");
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
            hub.OpenSettingsGroup(1);
            Assert.True(!Descendants<CheckBox>((Border)hub.Content).Any(c=>Equals(c.Content,"New Genesis")),"No legacy theme switch");
            hub.OpenSettingsGroup(3);
            var settingsButtons = Descendants<Button>(hub.FixBody).ToArray();
            var fetchMissing = settingsButtons.Single(b => b.Content is StackPanel sp && sp.Children.OfType<TextBlock>().Any(t => t.Text == "Fetch missing posters"));
            var refreshAll = settingsButtons.Single(b => b.Content is StackPanel sp && sp.Children.OfType<TextBlock>().Any(t => t.Text == "Refresh all metadata"));
            Assert.Equal("image", ((StackPanel)fetchMissing.Content).Children.OfType<PhIcon>().Single().Kind, "Fetch missing posters icon");
            Assert.True(fetchMissing.BorderThickness.Left >= 1 && fetchMissing.Background is SolidColorBrush fmBg && fmBg.Color != accent.Color, "Fetch missing posters is outlined, not solid");
            Assert.Equal("arrows-clockwise", ((StackPanel)refreshAll.Content).Children.OfType<PhIcon>().Single().Kind, "Refresh all metadata icon");
            var rememberSwitch = Descendants<CheckBox>(hub.FixBody).Single(c => Equals(c.Content, "Save encrypted for this Windows account"));
            Assert.True(rememberSwitch.Style == (Style)w.FindResource("PreferenceSwitch"), "TMDB remember toggle uses PreferenceSwitch");

            // Backup & advanced settings: Export ZIP is an outlined icon action beside Restore after closing.
            hub.OpenSettingsGroup(6);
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

            ImageSource? sceneArt=null;
            string? output = Environment.GetEnvironmentVariable("UTA_FIX_MATCH_PREVIEW");
            if (!string.IsNullOrEmpty(output))
            {
                Directory.CreateDirectory(output);
                foreach(var rtl in new[]{false,true})
                {
                    var preview=WorkspaceDialog.Create(w,rtl?"مسح سجل المشاهدة مع الاحتفاظ بمواضع الاستكمال؟":"Clear all watch history and keep resume positions?",rtl);
                    preview.WindowStartupLocation=WindowStartupLocation.Manual;
                    preview.Left=preview.Top=-10000;
                    preview.ShowActivated=false;
                    preview.Show();
                    ShotWindow(preview,output,rtl?"confirmation-ar":"confirmation-en");
                    preview.Close();
                }

                hub.OpenSettingsGroup(3);
                ShotWindow(w, output, "metadata-settings-genesis-en");

                hub.OpenSettingsGroup(6);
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

            timingExpander.IsExpanded=true;
            var subDelay=Descendants<Slider>(timingExpander).Single(s=>s.Maximum==30);
            var audioDelay=Descendants<Slider>(timingExpander).Single(s=>s.Maximum==5);
            void StepDelay(string title)=>Descendants<Button>(timingExpander).Single(b=>Equals(b.Content,title))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            subDelay.Value=.025;
            audioDelay.Value=.2;
            StepDelay("+0.5");StepDelay("+0.1");StepDelay("+0.1");StepDelay("-0.1");
            Assert.Near(.625,subDelay.Value,.00001,"Rapid presses retain the fine offset");
            Assert.Near(.2,audioDelay.Value,.00001,"Subtitle edits leave audio delay alone");
            if(!string.IsNullOrEmpty(output))
            {
                w.UpdateLayout();
                w.Scroll.ScrollToEnd();
                ShotWindow(w,output,"timing-delay");
            }
            StepDelay("-0.5");
            Assert.Near(.125,subDelay.Value,.00001,"Half second earlier");
            subDelay.Value=29.9;StepDelay("+0.5");
            Assert.Equal(30d,subDelay.Value,"Upper delay limit");
            subDelay.Value=-29.9;StepDelay("-0.5");
            Assert.Equal(-30d,subDelay.Value,"Lower delay limit");
            StepDelay("Reset sync");StepDelay("-0.1");
            Assert.Near(-.1,subDelay.Value,.00001,"Reset applies before the next click");
            Assert.Equal(0d,audioDelay.Value,"Reset also zeroes audio");
            StepDelay("Reset sync");
            timingExpander.IsExpanded=false;

            // Active panel icon is highlighted in top bar.
            var ccBtn = Descendants<Button>(w.Actions).Single(b => b.Content is PhIcon { Kind: "closed-captioning" });
            Assert.True(ccBtn.Background is SolidColorBrush ccBg && ccBg.Opacity > 0 && ccBg.Color.A > 0, "Active pane button highlighted");

            w.OpenSidePaneForTest("subtitles");
            var sampleStyle = Descendants<SubtitleSample>(w.SampleHost).Single();
            Assert.Equal(FlowDirection.LeftToRight, sampleStyle.FlowDirection, "Glyph geometry has a fixed drawing axis");
            Assert.Equal(1.25, sampleStyle.Scale, "Style preview inherits the chosen size");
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
                w.RefreshTheme();
                w.OpenSidePaneForTest("subtitles");
                w.OpenSidePaneForTest("subtitles");
                ShotWindow(w, output, "player-subtitles-genesis-ar");
                Assert.Equal(FlowDirection.LeftToRight, Descendants<SubtitleSample>(w.SampleHost).Single().FlowDirection,
                    "Arabic shaping must not mirror twice");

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

            // Simplified ImagePane & ViewPane checks.
            w.OpenSidePaneForTest("image");
            var colorsExpander = Descendants<Expander>(w.SidePaneForTest).Single(e => Equals(e.Header, "Colors & brightness"));
            var advancedExpander = Descendants<Expander>(w.SidePaneForTest).Single(e => Equals(e.Header, "Advanced options"));
            Assert.True(!colorsExpander.IsExpanded, "Colors & brightness expander collapsed by default");
            Assert.True(!advancedExpander.IsExpanded, "Advanced options expander collapsed by default");
            Assert.True(Descendants<Button>(colorsExpander).Any(b => b.Content is TextBlock tb && tb.Text == "Reset colors"), "Reset colors button inside Colors & brightness expander");

            w.OpenSidePaneForTest("view");
            w.UpdateLayout();
            var speedSlider=Descendants<Slider>(w.SidePaneForTest).Single(s=>s.Maximum==4);
            var track=(System.Windows.Controls.Primitives.Track)speedSlider.Template.FindName("PART_Track",speedSlider);
            double initialSpeed=speedSlider.Value;
            speedSlider.Value=1.75;
            w.UpdateLayout();
            var level=Descendants<ProgressBar>(VisualTreeHelper.GetChild(speedSlider,0)).Single();
            Assert.True(level.Value==speedSlider.Value && level.Minimum==speedSlider.Minimum && level.Maximum==speedSlider.Maximum,"Slider fill follows the real range");
            Assert.True(track.Value==1.75 && track.Thumb.ActualWidth>0,"Glass slider follows playback speed");
            track.Thumb.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(24,0)
                {RoutedEvent=System.Windows.Controls.Primitives.Thumb.DragDeltaEvent});
            Assert.True(speedSlider.Value>1.75,"Dragging the glass thumb advances playback speed");
            speedSlider.Value=initialSpeed;
            var volumeSlider=w.Sound.Children.OfType<Slider>().Single();
            double initialVolume=volumeSlider.Value;
            volumeSlider.Value=50;
            Assert.True(w.TryVolumeArrow("UP") && w.PrefsForTest.Volume==54,"Up raises player volume");
            Assert.True(w.TryVolumeArrow("DOWN") && w.PrefsForTest.Volume==50,"Down lowers player volume");
            Assert.True(!w.TryVolumeArrow("LEFT") && !w.TryVolumeArrow("RIGHT") && !w.TryVolumeArrow("Ctrl+UP"),"Leave seek and modified keys alone");
            volumeSlider.Value=99;
            w.TryVolumeArrow("UP");
            Assert.Equal(100.0,volumeSlider.Value,"Upper volume limit");
            volumeSlider.Value=1;
            w.TryVolumeArrow("DOWN");
            Assert.Equal(0.0,volumeSlider.Value,"Lower volume limit");
            volumeSlider.Value=initialVolume;
            var speed15 = Descendants<Button>(w.SidePaneForTest).Single(b => Equals(b.Content, "1.5×"));
            speed15.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(1.5, w.PrefsForTest.PlaybackSpeed, "1.5× pill sets PlaybackSpeed");
            var frameExpander = Descendants<Expander>(w.SidePaneForTest).Single(e => Equals(e.Header, "Frame & zoom"));
            Assert.True(!frameExpander.IsExpanded, "Frame & zoom expander collapsed by default");
            Assert.True(Descendants<Button>(frameExpander).Any(b => Equals(b.Content, "Reset zoom")), "Reset zoom button inside Frame & zoom expander");
            Assert.True(!Descendants<Button>(w.SidePaneForTest).Any(b => b.Content is TextBlock tb && tb.Text == "Audio & subtitles"), "Duplicate Audio & subtitles button removed from ViewPane");

            if (!string.IsNullOrEmpty(output))
            {
                Directory.CreateDirectory(output);
                w.Section("lang");
                w.RefreshTheme();

                w.OpenSidePaneForTest("image");
                ShotWindow(w, output, "player-image-simple-ar");

                w.OpenSidePaneForTest("view");
                ShotWindow(w, output, "player-view-simple-ar");

                w.OpenSidePaneForTest("view");
                hub.Open("all");
                hub.OpenSubtitlesReview(sample, sample[0]);
                ShotWindow(w, output, "library-subtitles-review-ar");

                w.Section("lang");
            }

            // Batch 2: Library Home onboarding, Settings & embedded Player settings checks.
            if (w.PrefsForTest.Arabic) w.Section("lang");
            hub.Open("home");
            var addMediaBtn = Descendants<Button>(hub.FixBody).Single(b => b.Content is StackPanel sp && sp.Children.OfType<TextBlock>().Any(t => t.Text == "Add media folder"));
            Assert.Equal("plus", ((StackPanel)addMediaBtn.Content).Children.OfType<PhIcon>().Single().Kind, "Onboarding Add media folder icon");
            Assert.True(addMediaBtn.BorderThickness.Left >= 1, "Onboarding Add media folder is outlined");

            hub.OpenSettingsGroup(0);
            Assert.Equal(7, hub.SettingsSectionCount, "Settings sidebar consolidated to 7 sections");
            Assert.True(hub.FixBody.Children.OfType<Border>().Count(b=>b.Background==Glass.Card)>=2,"General groups use the glass surface");
            var generalExpanders = Descendants<Expander>(hub.FixBody).ToArray();
            Assert.True(generalExpanders.Any(e => Equals(e.Header, "System tray & background")), "General has System tray & background expander");
            Assert.True(generalExpanders.Any(e => Equals(e.Header, "Capture auto-start")), "General has Capture auto-start expander");

            w.UpdateLayout();
            var tray = generalExpanders.First();
            var trigger = (System.Windows.Controls.Primitives.ToggleButton)tray.Template.FindName("Open",tray);
            Assert.True(trigger.ActualWidth>=tray.ActualWidth-4,"The whole group header is clickable");
            bool expanded = tray.IsExpanded;
            trigger.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,!expanded);
            w.UpdateLayout();
            Assert.True(tray.IsExpanded != expanded,"Glass group can open");
            trigger.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,expanded);
            Assert.Equal(expanded,tray.IsExpanded,"Glass group can close");
            if(!string.IsNullOrEmpty(output))ShotWindow(w,output,"general-glass-en");
            hub.OpenSettingsGroup(1);
            var homeLayoutExpander = Descendants<Expander>(hub.FixBody).Single(e => Equals(e.Header, "Home layout"));
            Assert.True(!homeLayoutExpander.IsExpanded, "Home layout expander collapsed by default");

            hub.OpenSettingsGroup(2);
            if(!string.IsNullOrEmpty(output))ShotWindow(w,output,"folders-glass-en");
            var indexingExpander = Descendants<Expander>(hub.FixBody).Single(e => Equals(e.Header, "Advanced indexing"));
            Assert.True(!indexingExpander.IsExpanded, "Advanced indexing expander collapsed by default");

            hub.OpenSettingsGroup(4, 0);
            Assert.True(Descendants<Button>(hub.FixBody).Any(b => Equals(b.Content, "1.5×")), "Playback settings includes 1.5× speed pill");
            Assert.True(Descendants<CheckBox>(hub.FixBody).Any(c => Equals(c.Content, "Auto-skip intro")), "Auto-skip intro toggle visible");

            hub.OpenSettingsGroup(4, 2);
            if(!string.IsNullOrEmpty(output))
            {
                double oldWidth = w.Width;
                w.Width = 780;
                ShotWindow(w,output,"audio-glass-small");
                w.Width = oldWidth;
                hub.OpenSettingsGroup(4,1);
                ShotWindow(w,output,"video-glass-en");
                hub.OpenSettingsGroup(4,2);
            }
            var timingStyleExpander = Descendants<Expander>(hub.FixBody).Single(e => Equals(e.Header, "Timing & advanced styling"));
            Assert.True(!timingStyleExpander.IsExpanded, "Timing & advanced styling expander collapsed by default");

            hub.OpenSettingsGroup(5);
            Assert.True(Descendants<TextBlock>(hub.FixBody).Any(t => t.Text == "Ctrl + J"), "Hotkeys card displays Ctrl + J shortcut");
            Assert.True(Descendants<TextBlock>(hub.FixBody).Any(t => t.Text == "S"), "Hotkeys card displays S screenshot shortcut");

            hub.OpenSettingsGroup(6);
            var devToolsExpander = Descendants<Expander>(hub.FixBody).Single(e => Equals(e.Header, "MPV developer tools"));
            Assert.True(!devToolsExpander.IsExpanded, "MPV developer tools expander collapsed by default");

            // Verify ChapterMarkers canvas renders ticks for interior chapters.
            w.EndEmbeddedSettings();
            hub.Hide();
            w.UpdateLayout();
            Track[] previewChapters =
            [
                new(0, "1   Prologue", "Prologue", Start: 0),
                new(1, "2   Opening", "Opening", Start: 95),
                new(2, "3   Ending", "Ending", Start: 1200),
            ];
            w.DrawChapterMarkers(previewChapters, 1440);
            Assert.Equal(2, w.ChapterMarkers.Children.Count, "Two interior chapter markers drawn on SeekBar");

            if (!string.IsNullOrEmpty(output))
            {
                Directory.CreateDirectory(output);
                w.Section("lang");
                w.RefreshTheme();

                w.DrawChapterMarkers(previewChapters, 1440);
                w.SetPreviewNoticeForTest("تم تخطّي المقدمة", "تراجع");
                ShotWindow(w, output, "player-chapter-markers-ar");

                hub.Open("home");
                ShotWindow(w, output, "home-onboarding-genesis-ar");

                hub.OpenSettingsGroup(0);
                ShotWindow(w, output, "settings-general-genesis-ar");

                hub.OpenSettingsGroup(4, 0);
                ShotWindow(w, output, "settings-player-7-ar");

                hub.OpenSettingsGroup(5);
                ShotWindow(w, output, "settings-capture-hotkeys-7-ar");

                hub.OpenSettingsGroup(6);
                ShotWindow(w, output, "settings-backup-advanced-7-ar");
            }

            w.PrefsForTest.AutoSkipIntro = false;
            if(!string.IsNullOrEmpty(output))
            {
                var mediaRoot = Directory.CreateDirectory(Path.Combine(LocalFiles.Root,"Test library")).FullName;
                using var catalog = new Catalog(LocalFiles.Root);
                catalog.Put("main", new Options {Roots=[new(mediaRoot,"anime","Media")],Online=false});
                var backdrop = new DrawingVisual();
                using (var dc = backdrop.RenderOpen())
                {
                    dc.DrawRectangle(new LinearGradientBrush(Colors.MidnightBlue,Colors.Coral,75),null,new Rect(0,0,640,360));
                    dc.DrawEllipse(Brushes.Cornsilk,null,new Point(470,120),45,45);
                    dc.DrawEllipse(Brushes.DarkSlateBlue,null,new Point(120,400),440,250);
                    dc.DrawEllipse(Brushes.MidnightBlue,null,new Point(570,420),510,220);
                }
                var bmp = new RenderTargetBitmap(640,360,96,96,PixelFormats.Pbgra32);
                bmp.Render(backdrop);
                sceneArt=bmp;
                var jpg = new JpegBitmapEncoder();
                jpg.Frames.Add(BitmapFrame.Create(bmp));
                using(var stream = File.Create(Path.Combine(mediaRoot,"fanart.jpg"))) jpg.Save(stream);
                foreach (var name in new[]{"Moonlight","Ocean View"})
                {
                    string file = Path.Combine(mediaRoot,name+" S01E02.mkv");
                    catalog.Put(file,new Asset(file,mediaRoot,"anime",1,2,DateTime.UtcNow,MediaName.Parse(file,"anime"),1440,1080));
                    hub.RecordViewing(file,540,1440,false);
                }
                hub.Open("continue");
                ShotWindow(w,output,"glass-resume-ar");
                Assert.True(Descendants<TextBlock>(hub.FixBody).Any(t=>t.Text.Contains("15")), "Continue watching shows remaining minutes");
                hub.Open("all");
                Pump(300);
                ShotWindow(w,output,"posters-ar");
                var poster = Descendants<Border>(hub.FixBody).FirstOrDefault(b=>b.Height==w.PosterWidth*1.5) ?? throw new Exception("Poster not found");
                var next = catalog.Recognized().FirstOrDefault(f=>f.Path.StartsWith(mediaRoot,StringComparison.OrdinalIgnoreCase)) ?? throw new Exception("Test asset not found");
                hub.ShowPreview(poster,[next]);
                Pump(300);
                ShotWindow(w,output,"cinematic-hover-ar");
                var detailsButton = Descendants<Button>((Border)hub.Content).Single(b=>Equals(b.Content,"التفاصيل"));
                try
                {
                    Metadata.ActiveShow=next.Show;
                    detailsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    if(SystemParameters.ClientAreaAnimation)Assert.True(hub.PosterInFlight,"Loaded poster starts the transition");
                    Pump(350);
                    var waiting=Descendants<StackPanel>(hub.FixBody).Single(p=>!p.IsHitTestVisible&&p.Children.Count==3&&p.Children.OfType<Grid>().Count()==3);
                    Assert.True(waiting.IsVisible,"Metadata skeleton shown during the request");
                    ShotWindow(w,output,"metadata-loading");
                    Metadata.ActiveShow="";
                    Pump(720);
                    Assert.True(!waiting.IsVisible,"Loading lines leave when fetching finishes");
                }
                finally{Metadata.ActiveShow="";}
                Assert.True(!hub.PosterInFlight,"No transition overlay survives navigation");
                Assert.Equal(next.Show,hub.Snapshot().Detail,"Preview opens selected work");
                ShotWindow(w,output,"floating-ar");
                hub.Back();
                Assert.Equal("",hub.Snapshot().Detail,"Dismiss returns to browse");
                Assert.Equal("all",hub.Snapshot().Tab,"Category retained");
                hub.Hide();
                bool savedAutoNext = w.PrefsForTest.Next;
                w.PrefsForTest.Next = true;
                var plan = new QueuePlan(catalog,new Work(),new Matcher([]),new(){{next.Path,next}},90);
                var queue = new UTA.Player.Details([],[],[],["first.mkv",next.Path],"");
                var playback = new Playback("first.mkv",0,95,100,false,false,100,1,1,0,0,-1,0,0,1,100,0,"",queue);
                var landing=w.Landing.Visibility;
                w.Landing.Visibility=Visibility.Collapsed;
                w.Host.Visibility=Visibility.Visible;
                w.UpdateLayout();
                w.ShowEpisodeActions(playback,queue,plan);
                Pump(300);
                Assert.Equal("S01E02",w.NextNumber.Text,"Next episode label");
                Assert.True(w.NextArt.Background is ImageBrush,"Local next artwork");
                Assert.True(w.Credits.IsVisible&&w.CancelFollowing.IsVisible,"Countdown preview can be cancelled");
                Assert.True(w.CreditsArt.Background is ImageBrush&&w.CreditsMeta.Text.Contains("S01E02"),"Next backdrop and episode metadata");
                Assert.True(w.Host.ActualWidth>0&&w.Host.ActualWidth<w.Screen.ActualWidth*.5,"Video fits the credits frame");
                ShotWindow(w,output,"next-ar");
                w.ShowEpisodeActions(playback with { Time=15 },queue,plan);
                Assert.True(!w.Credits.IsVisible&&double.IsNaN(w.Host.Width),"Seek away restores full video");
                w.Width=770;
                w.UpdateLayout();
                w.ShowEpisodeActions(playback,queue,plan);
                w.UpdateLayout();
                Assert.True(w.NextCard.IsVisible&&w.CancelFollowing.IsVisible&&!w.Credits.IsVisible,"Compact countdown");
                w.Width=1120;
                w.UpdateLayout();
                w.Host.Visibility=Visibility.Collapsed;
                w.Landing.Visibility=landing;
                w.ShowEpisodeActions(playback with { Index=1,Path=next.Path },queue,plan);
                Assert.True(!w.NextCard.IsVisible&&!w.Credits.IsVisible,"Last item has no preview");
                w.PrefsForTest.Next=false;
                w.ShowEpisodeActions(playback,queue,plan);
                Assert.True(!w.Credits.IsVisible,"Auto next disabled");
                w.PrefsForTest.Next = savedAutoNext;

                w.OpenSidePaneForTest("list");
                w.SidePaneForTest.Children.Clear();
                var items=Enumerable.Range(1,6).Select(i=>{
                    string path=Path.Combine(mediaRoot,$"Moonlight S01E{i:00}.mkv");
                    return next with{Path=path,Name=MediaName.Parse(path,"anime")};
                }).ToArray();
                var series=plan with{Files=items.ToDictionary(f=>f.Path)};
                // The second episode has its own local still, separate from the series backdrop.
                var still=new JpegBitmapEncoder();
                still.Frames.Add(BitmapFrame.Create(new CroppedBitmap(bmp,new Int32Rect(0,0,280,280))));
                using(var outputFile=File.Create(Path.ChangeExtension(items[1].Path,".jpg")))still.Save(outputFile);
                series.Save(items[2].Path,1440,1440,true);
                int chosen=-1;
                w.Seek.Maximum=1440;
                w.Seek.Value=490;
                w.QueueRows(queue with{Paths=items.Select(f=>f.Path).ToArray()},playback with{Time=490,Duration=1440},
                    series,[new(items[1].Path,items[1].Stamp,540,1440,DateTime.UtcNow)],i=>chosen=i);
                Pump(400);
                var buttons=w.SidePaneForTest.Children.OfType<Button>().ToArray();
                Assert.Equal(6,buttons.Length,"Episode queue keeps every file");
                Assert.True(Descendants<Border>(buttons[0]).Any(b=>b.Background is ImageBrush),"Visible episode uses local art");
                Assert.Equal(540d,Descendants<ProgressBar>(buttons[1]).Single().Value,"Saved episode progress");
                var ownArt=Descendants<Border>(buttons[1]).Select(b=>b.Background).OfType<ImageBrush>().Single();
                Assert.True(ownArt.ImageSource.Width==ownArt.ImageSource.Height,"Episode still wins over shared art");
                Assert.Equal(1440d,Descendants<ProgressBar>(buttons[2]).Single().Value,"Completion during playback is visible immediately");
                w.Seek.Value=565;
                Assert.Equal(565d,Descendants<ProgressBar>(buttons[0]).Single().Value,"Live episode follows playback");
                buttons[2].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(2,chosen,"Episode click selects its exact playlist position");
                var previewCard=PlayerWindow.SeekCard(out var frame,out var timestamp,out var chapter);
                frame.Background=new ImageBrush(bmp);
                frame.Child.Visibility=Visibility.Collapsed;
                frame.Visibility=chapter.Visibility=Visibility.Visible;
                chapter.Text="Opening";
                timestamp.Text="09:25";
                previewCard.HorizontalAlignment=HorizontalAlignment.Center;
                previewCard.VerticalAlignment=VerticalAlignment.Bottom;
                w.Elapsed.Text="09:25";w.Total.Text="24:00";
                w.Notice.Visibility=Visibility.Collapsed;
                previewCard.Margin=new Thickness(0,0,210,5);
                Grid.SetRow(previewCard,1);
                w.Shell.Children.Add(previewCard);
                ShotWindow(w,output,"episode-list-seek");
                w.Shell.Children.Remove(previewCard);
                w.OpenSidePaneForTest("list");
                var skeleton=Hub.SkeletonShelf(150);
                Assert.True(!skeleton.IsHitTestVisible && skeleton.Children.Count>0,"Indexing placeholders cannot be selected");
                w.Shell.Children.Add(skeleton);
                Grid.SetRow(skeleton,1);
                skeleton.Background=Glass.Backdrop;
                ShotWindow(w,output,"loading");
                w.Shell.Children.Remove(skeleton);
            }
            hub.Hide();
            w.EndEmbeddedSettings();
            w.Section("player");
            w.SetPlayingTitle(sample[1].Path);
            w.FloatChrome(true);
            w.UpdateLayout();
            Assert.True(w.TimePair.Visibility==Visibility.Visible&&w.TopBar.Parent!=w.Shell,"Cinematic playback layout");
            if(!string.IsNullOrEmpty(output))
            {
                // Render the real child HWND visuals over a synthetic backdrop, never the desktop.
                void CinemaShot(string name,bool? pausedArabic=null)
                {
                    Pump(160);
                    w.UpdateLayout();
                    var canvas=new DrawingVisual();
                    var area=new Rect(w.Shell.RenderSize);
                    using(var dc=canvas.RenderOpen())
                    {
                        dc.DrawRectangle(new ImageBrush(sceneArt!){Stretch=Stretch.UniformToFill},null,area);
                        foreach(var control in new[]{w.TopBar,w.Transport})
                        {
                            var strip=(FrameworkElement)PresentationSource.FromVisual(control).RootVisual;
                            var offset=strip.PointToScreen(new Point())-w.Shell.PointToScreen(new Point());
                            var dpi=VisualTreeHelper.GetDpi(w.Shell);
                            var pos=new Point(offset.X/dpi.DpiScaleX,offset.Y/dpi.DpiScaleY);
                            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(strip.ActualWidth),
                                (int)Math.Ceiling(strip.ActualHeight),96,96,PixelFormats.Pbgra32);
                            bitmap.Render(strip);
                            dc.DrawImage(bitmap,new Rect(pos,strip.RenderSize));
                        }
                        if(pausedArabic is bool rtl)
                        {
                            var card=new PlayerWindow.PauseCard();
                            card.Display(rtl?"سماء الليل":"Night Sky",rtl?"الحلقة 2":"Episode 2",rtl?9308:1440,rtl?4556:565,rtl);
                            var size=new Size(Math.Clamp(area.Width*.42,392,560),124);
                            card.Measure(size);card.Arrange(new Rect(size));card.UpdateLayout();
                            dc.DrawRectangle(new VisualBrush(card),null,new Rect(new Point(rtl?area.Width-size.Width-24:24,72),size));
                        }
                    }
                    var result=new RenderTargetBitmap((int)area.Width,(int)area.Height,96,96,PixelFormats.Pbgra32);
                    result.Render(canvas);
                    var png=new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(result));
                    using var file=File.Create(Path.Combine(output,name+".png"));
                    png.Save(file);
                }
                w.Elapsed.Text="09:25";w.Total.Text="24:00";
                w.Seek.Maximum=1440;w.Seek.Value=565;
                w.Notice.Visibility=Visibility.Collapsed;
                CinemaShot("cinema-header");
                w.SharedTitle.Opacity=0;
                CinemaShot("paused-en",false);
                w.SharedTitle.Opacity=1;
                double originalWidth=w.Width;
                w.Width=750;
                Pump(130);
                w.Elapsed.Text="1:15:56";w.Total.Text="2:35:08";
                w.Seek.Maximum=9308;w.Seek.Value=4556;
                w.FileTitle.Text=new string('W',110);
                w.UpdateLayout();
                Assert.True(w.EpisodeCaption.TranslatePoint(new Point(w.EpisodeCaption.ActualWidth,0),w.TopBar).X
                    <=w.Actions.TranslatePoint(new Point(),w.TopBar).X,"Episode stays clear of controls");
                Assert.True(w.Buttons.TranslatePoint(new Point(w.Buttons.ActualWidth,0),w.Transport).X
                    <=w.TimePair.TranslatePoint(new Point(),w.Transport).X,"Transport stays clear of hour-long timestamps");
                CinemaShot("cinema-small");
                w.SharedTitle.Opacity=0;
                CinemaShot("paused-ar",true);
                w.SharedTitle.Opacity=1;
                w.Width=originalWidth;
                Pump(120);
            }
            w.FloatChrome(false);
            w.UpdateLayout();
            Assert.True(w.InlineElapsed.Visibility==Visibility.Visible&&w.InlineElapsed.Text==w.Elapsed.Text,"Inline player timestamps restored");
            w.SetPlayingTitle(null);
            Track[] tracks = [new(3, "Japanese · Stereo"), new(7, "Arabic · ASS")];
            w.UpdateLayout();
            var gear = Descendants<Button>(w.Views).Single(b=>b.Content is PhIcon {Kind:"gear-six"});
            gear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var popup = w.Shell.Children.OfType<System.Windows.Controls.Primitives.Popup>()
                .Single(p=>p.PlacementTarget==w.Transport);
            Pump(70);
            Assert.True(popup.IsOpen,"Quick settings popup opened");
            Assert.True(w.Side.Visibility==Visibility.Collapsed,"Quick controls do not require a side pane");
            var quality = Descendants<ComboBox>(popup.Child).First();
            quality.SelectedIndex = Array.IndexOf(Picture.Presets,"Cinema");
            Assert.True(!popup.IsOpen,"Quality selection dismisses quick controls");
            Pump(70);
            foreach (bool arabic in new[]{false,true})
            {
                if (w.PrefsForTest.Arabic != arabic) w.Section("lang");
                w.RefreshTheme();
                var quick = w.QuickPanel(tracks,tracks,3,7);
                var choices = Descendants<ComboBox>(quick).ToArray();
                Assert.Equal(3, choices.Length, "Quick picture, subtitle and audio controls");
                Assert.Equal(2, choices[1].SelectedIndex, "Selected subtitle by ID");
                Assert.Equal(1, choices[2].SelectedIndex, "Selected audio by ID");
                Assert.Equal(0, Descendants<ComboBox>(w.QuickPanel([],[],-1,-1)).Last().SelectedIndex, "No audio selected");
                if (!string.IsNullOrEmpty(output))
                {
                    var hud = w.HudPanel("speaker-high", "72%", .72);
                    hud.HorizontalAlignment = HorizontalAlignment.Center;
                    hud.VerticalAlignment = VerticalAlignment.Top;
                    hud.Margin = new Thickness(0,50,0,0);
                    quick.Width = 674;
                    quick.VerticalAlignment = VerticalAlignment.Bottom;
                    quick.Margin = new Thickness(0,0,0,8);
                    var preview = new Grid { Children = {hud, quick} };
                    Grid.SetRow(preview,1);
                    w.Shell.Children.Add(preview);
                    ShotWindow(w,output,arabic?"quick-ar":"quick-en");
                    w.Shell.Children.Remove(preview);
                }
            }
        }
        finally
        {
            w.Close();
        }
    });
}
