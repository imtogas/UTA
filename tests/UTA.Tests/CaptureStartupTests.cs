using UTA.Engine.Audio;
using UTA.Player;
using UTA.Settings;
using UTA.Ui;

namespace UTA.Tests;

public static class CaptureStartupTests
{
    [Test]
    public static void Offline_monitor_choices_use_Windows_interface_or_GDI_id()
    {
        var choices = App.Displays.Choices([
            new(@"\\.\DISPLAY1", "GPU", "panel-id", false),
            new(@"\\.\DISPLAY2", "GPU", "", true)
        ], _ => (2560, 1440, 144));
        Assert.Equal(@"\\.\DISPLAY2", Engine.VideoMath.PickMonitor(choices, "")!.Id, "primary");
        Assert.Equal("panel-id", Engine.VideoMath.PickMonitor(choices, "PANEL-ID")!.Id, "saved choice");
        Assert.Equal(144, choices[0].Hz, "refresh rate");
        Assert.True(SettingsViewModel.LaunchError(3).Contains("Kairos"), "recorder conflict");
        Assert.True(SettingsViewModel.LaunchError(-1).Contains("0xFFFFFFFF"), "exit code");
    }

    [Test]
    public static void Offline_screen_list_yields_to_engine_when_ready()
    {
        var view = new SettingsViewModel();
        view.RefreshScreens();
        Assert.Equal(App.Displays.All().Count, view.Monitors.Count, "Windows display count");
        Console.WriteLine($"Windows displays without recorder: {view.Monitors.Count}");
        view.Seed(null, new App.CapsDto([new("obs-id", "OBS", 1920, 1080, true)], [], [], [], [], ""));
        Assert.Equal("obs-id", view.MonitorId, "libobs wins");
    }

    [Test]
    public static void New_workspace_requires_opt_in_and_preserves_preferences_when_reopened()
    {
        string file = Path.Combine(SettingsStore.LocalDataDir, "preferences.json");
        Directory.CreateDirectory(SettingsStore.LocalDataDir);
        var prefs = LocalFiles.Read<PlayerPrefs>(file);
        Assert.True(!prefs.AutoStartCapture && !prefs.AutoEnableReplay && !prefs.StartInTray, "opt-in defaults");
        prefs.StartInTray = prefs.AutoStartCapture = prefs.AutoEnableReplay = true;
        LocalFiles.Write(file, prefs);

        var reopened = LocalFiles.Read<PlayerPrefs>(file);
        Assert.True(reopened.StartInTray && reopened.AutoStartCapture && reopened.AutoEnableReplay, "preferences reload");
        Assert.Equal("--background --workspace-capture --enable-replay",
            string.Join(" ", PlayerWindow.CaptureArguments(background: true, reopened.AutoEnableReplay)), "silent startup command");
        Assert.Equal("--background --workspace-capture",
            string.Join(" ", PlayerWindow.CaptureArguments(background: true, enableReplay: false)), "no replay override");
    }

    [Test]
    public static void Capture_startup_only_enables_replay_when_requested_and_preserves_smart_save()
    {
        string file = SettingsStore.DefaultPath;
        UTA.Program.PrepareWorkspaceCapture(file, enableReplay: false);
        var profile = SettingsStore.Load(file);
        Assert.True(!profile.Replay.Enabled && !profile.Voice.Enabled, "fresh profile is safe");
        profile.Voice.Enabled = true;
        profile.Video.Fps = 30;
        SettingsStore.Save(file, profile);

        UTA.Program.PrepareWorkspaceCapture(file, enableReplay: true);
        UTA.Program.PrepareWorkspaceCapture(file, enableReplay: false);
        var restarted = SettingsStore.Load(file);
        Assert.True(restarted.Replay.Enabled && restarted.Voice.Enabled, "replay and prior Smart Save preferences");
        Assert.Equal(30, restarted.Video.Fps, "capture settings remain");
    }

    [Test]
    public static void A_volume_only_import_waits_for_apply()
    {
        var current = SettingsStore.NewInstall();
        current.Audio.Sources.Add(new AudioSource { Id = "app:music", Kind = AudioSourceKind.App, Target = "Music" });
        var view = new SettingsViewModel();
        view.SeedSettings(current);
        var imported = SettingsStore.Copy(current);
        imported.Audio.Sources[0].Volume = .25;
        string source = Path.Combine(SettingsStore.LocalDataDir, "levels.json");
        SettingsStore.Save(source, imported);

        view.ImportAudioProfile(source);
        Assert.True(view.ApplyCommand.CanExecute(null), "volume-only import can be applied");
        Assert.True(!view.LiveDue && !view.ApplyDue, "import waits for review");
        view.ApplyCommand.Execute(null);
        Assert.Equal(.25, SettingsStore.Load(SettingsStore.DefaultPath).Audio.Sources[0].Volume);
    }

    [Test]
    public static void Audio_only_import_keeps_manual_game_device_and_independent_tracks()
    {
        var original = SettingsStore.NewInstall();
        original.Audio.Sources =
        [
            new AudioSource { Id = "mic", Kind = AudioSourceKind.Microphone, Volume = .25 },
            new AudioSource { Id = "output:voice", Kind = AudioSourceKind.Output, Target = "voice", Label = "Voice Chat" },
            new AudioSource { Id = "output:game", Kind = AudioSourceKind.Output, Target = "game", Label = "Game" },
            new AudioSource { Id = "output:web", Kind = AudioSourceKind.Output, Target = "web", Label = "Browser" }
        ];
        original.Video.Fps = 30;
        string legacy = Path.Combine(SettingsStore.LocalDataDir, "old.json");
        SettingsStore.Save(legacy, original);
        string before = File.ReadAllText(legacy);
        var newProfile = SettingsStore.NewInstall();
        newProfile.Video.Fps = 60;
        var view = new SettingsViewModel();
        view.SeedSettings(newProfile);
        view.ImportAudioProfile(legacy);
        view.ApplyCommand.Execute(null);

        var saved = SettingsStore.Load(SettingsStore.DefaultPath);
        Assert.Equal(before, File.ReadAllText(legacy), "original remains untouched");
        Assert.Equal(60, saved.Video.Fps, "only audio imported");
        Assert.Equal(192, saved.Audio.BitrateKbps);
        Assert.Equal(AudioLayout.Separate, saved.Audio.Layout);
        Assert.Equal(.25, saved.Audio.Sources[0].Volume);
        Assert.Equal("Mix,Microphone,Voice Chat,Game,Browser", string.Join(",", TrackPlanner.Plan(saved.Audio).Names));
        Assert.True(saved.Audio.Sources.All(row => row.Kind != AudioSourceKind.Game), "manual Game survives without automatic Game");
    }
}
