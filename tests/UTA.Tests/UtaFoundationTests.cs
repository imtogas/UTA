using UTA.Engine.Edit;
using UTA.Engine.Voice;
using UTA.Engine.Share;
using UTA.Foundation;
using UTA.Settings;

namespace UTA.Tests;

public static class UtaFoundationTests
{
    [Test]
    public static void UtaVoiceImport()
    {
        string source = Path.Combine(Path.GetTempPath(), "voice-source");
        string target = Path.Combine(Path.GetTempPath(), "voice-target");
        var reader = new KairosImport(source, source);
        var profile = new AppSettings();
        profile.Voice.Enabled = true;
        profile.Voice.Sensitivity = VoiceSensitivity.Strict;
        SettingsStore.Save(reader.Source, profile);
        var wav = Engine.Voice.WavFile.Read(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Voice", "chat_v1_1.wav"));
        foreach (var action in new[] { VoiceAction.Clip, VoiceAction.Shot })
            Engine.Voice.VoicePhrase.SaveSamples(Path.Combine(source, "voice"), [wav, wav, wav], action);
        var result = reader.ImportVoice(target);
        Assert.Equal(VoiceSensitivity.Strict, result.Sensitivity);
        Assert.Equal(2, result.Count);
        Assert.Equal(0, reader.ImportVoice(target).Count);
        Assert.Equal(3, Engine.Voice.VoicePhrase.LoadSamples(target).Count);
        Assert.Equal(3, Engine.Voice.VoicePhrase.LoadSamples(target, VoiceAction.Shot).Count);
    }

    [Test]
    public static void First_run_window_imports_a_test_profile_in_a_private_folder()
    {
        Assert.True(SettingsStore.OwnDataFolder, "test data only");
        string source = Path.Combine(Path.GetTempPath(), "onboarding");
        var reader = new KairosImport(source, source);
        var profile = new AppSettings();
        profile.Replay.Seconds = 165;
        SettingsStore.Save(reader.Source, profile);
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new FirstRun(reader)
                {
                    ShowInTaskbar = false, ShowActivated = false, Opacity = 0,
                    WindowStartupLocation = System.Windows.WindowStartupLocation.Manual, Left = -30000, Top = -30000,
                };
                var timeout = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
                timeout.Tick += (_, _) => window.Close();
                window.ContentRendered += (_, _) =>
                {
                    window.LanguageButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    window.ImportButton.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                };
                timeout.Start();
                bool? imported = window.ShowDialog();
                timeout.Stop();
                Assert.True(imported == true, "first-run import did not complete");
            }
            catch (Exception e) { error = e; }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(12000), "first-run window timeout");
        if (error != null) throw error;
        var result = SettingsStore.Load(SettingsStore.DefaultPath);
        Assert.Equal(165, result.Replay.Seconds);
        Assert.Equal("en", result.General.Language);
        Assert.True(!result.Replay.Enabled && !result.General.StartWithWindows, "opt in first");
    }

    [Test]
    public static void Migrates_existing_media_and_independent_drafts_without_taking_ownership()
    {
        string source = Path.Combine(Path.GetTempPath(), "source"), dest = Path.Combine(Path.GetTempPath(), "dest");
        Directory.CreateDirectory(source);
        var s = new AppSettings();
        s.Audio.Layout = AudioLayout.Separate;
        s.Video.Codec = VideoCodec.Av1;
        s.Normalize();
        s.Audio.Sources[0].Volume = 0.64;
        s.Replay.Seconds = 180;
        s.Output.Folder = source;
        s.Output.MaxFolderGb = 20;
        s.Voice.Enabled = true;
        string json = SettingsStore.Serialize(s);
        File.WriteAllText(Path.Combine(source, "settings.json"), json);
        string clip = Path.Combine(source, "test.mp4");
        File.WriteAllText(clip, "fixture");
        File.WriteAllText(Path.Combine(source, "clips.txt"), clip);
        File.WriteAllText(Path.Combine(source, "kept.txt"), clip);
        string drafts = Path.Combine(source, "Drafts");
        string takes = EditDraft.TakesFolder(drafts, clip);
        Directory.CreateDirectory(takes);
        string file = Path.Combine(takes, "1.wav");
        File.WriteAllText(file, "voice");
        var p = EditProject.For(clip, 10).SplitAt(4).With(new SoundItem(Guid.NewGuid(), 0, 2, file, 0, 1) { Kind = SoundKind.Voice });
        EditDraft.Save(drafts, clip, p);
        var reader = new KairosImport(source, source);
        reader.Import(dest, dest, false, "ar");
        var imported = SettingsStore.Load(Path.Combine(dest, "settings.json"));
        Assert.Equal(VideoCodec.Av1, imported.Video.Codec);
        Assert.Equal(180, imported.Replay.Seconds);
        Assert.Equal(0.64, imported.Audio.Sources[0].Volume);
        Assert.Equal(s.Audio.Sources.Count, imported.Audio.Sources.Count);
        Assert.True(!imported.Replay.Enabled && !imported.Voice.Enabled && !imported.General.StartWithWindows, "sensitive flags");
        Assert.Equal(0, imported.Output.MaxFolderGb);
        Assert.Equal(source, imported.Output.Folder);
        Assert.Equal(clip, File.ReadAllText(Path.Combine(dest, "kept.txt")));
        Assert.True(!File.Exists(Path.Combine(dest, "clips.txt")) && !File.Exists(Path.Combine(dest, "test.mp4")), "no cleanup ownership or duplicate video");
        string copy = Path.Combine(dest, "Drafts");
        var project = EditDraft.Load(copy, clip, 10)!;
        Assert.Equal(2, project.Kept.Count);
        Assert.Equal(Path.Combine(EditDraft.TakesFolder(copy, clip), "1.wav"), project.Items.OfType<SoundItem>().Single().File);
        Assert.Equal("voice", File.ReadAllText(project.Items.OfType<SoundItem>().Single().File));
        EditDraft.Delete(copy, clip);
        Assert.True(File.Exists(file) && EditDraft.Load(drafts, clip, 10) != null, "original draft untouched");
        Assert.Equal(json, File.ReadAllText(reader.Source));
        Assert.Equal("fixture", File.ReadAllText(clip));
        try { reader.Import(dest, dest, true, "en"); throw new Exception("overwrote profile"); }
        catch (IOException) { }
    }

    [Test]
    public static void Invalid_profile_never_repairs_or_overwrites_original()
    {
        string source = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "broken")).FullName;
        var reader = new KairosImport(source, source);
        File.WriteAllText(reader.Source, "{");
        File.WriteAllText(reader.Source + ".bak", SettingsStore.Serialize(new()));
        try { reader.Read(); throw new Exception("accepted broken settings"); }
        catch (System.Text.Json.JsonException) { }
        Assert.Equal("{", File.ReadAllText(reader.Source));
        Assert.Equal(2, Directory.GetFiles(source).Length);
    }

    [Test]
    public static void Fresh_install_requires_opt_in()
    {
        var s = SettingsStore.NewInstall();
        s.Normalize();
        Assert.True(!s.Replay.Enabled && !s.General.StartWithWindows && !s.General.CheckUpdates, "background actions disabled");
        Assert.True(!s.Audio.Mic && !s.Audio.Sources.Any(r => r.Kind == AudioSourceKind.Microphone), "mic off");
        Assert.Equal(AppInfo.IsRelease ? "UTA" : "UTA Dev", AppInfo.Name);
        Assert.True(!AppInfo.PipeName.StartsWith("Kairos"), "no shared commands");
        Assert.Equal(AppInfo.ProfileName, Path.GetFileName(OutputSettings.DefaultFolder));
    }

    [Test]
    public static void Capture_lease_is_exclusive()
    {
        using var held = new Mutex(false, @"Local\Kairos.Engine");
        using var second = CaptureLease.Acquire();
        Assert.True(second == null, "must not run a second capture engine");
    }

    [Test]
    public static void Verify_local_test_footage()
    {
        string? folder = Environment.GetEnvironmentVariable("UTA_TEST_FOOTAGE");
        if (folder == null) Assert.Skip("needs short, consented local recording");
        TestFfmpeg.Load();
        var files = Directory.GetFiles(folder, "*.mp4", SearchOption.AllDirectories);
        Assert.Equal(2, files.Length);
        bool picture = true;
        foreach (var path in files)
        {
            var info = ClipTranscoder.Probe(path);
            using var grabber = new FrameGrabber(path);
            int colours = new[] { 0.5, info.Duration / 2, info.Duration - 0.3 }.Max(t =>
                grabber.Grab(t, 320, exact: true)!.Bgra.Chunk(4).Select(bytes => BitConverter.ToUInt32(bytes)).Distinct().Count());
            Console.WriteLine($"{info.Width}x{info.Height} {info.VideoCodec} {info.Duration:F2}s {info.Fps:F2}fps colors={colours}");
            picture &= colours > 8;
            Assert.True(info.Duration > 1 && info.Width == 1920 && info.Height == 1080, "valid video");
            Assert.Near(60, info.Fps, 1);
        }
        Assert.True(picture, "screen has no visible detail");
    }
}
