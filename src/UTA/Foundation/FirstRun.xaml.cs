using System.Windows;
using UTA.Settings;

namespace UTA.Foundation;

internal static class CaptureLease
{
    // Kairos 1.2.4 uses createdNew to decide whether to start a recorder. Acquire before any migration.
    public static Mutex? Acquire()
    {
        try
        {
            var mutex = new Mutex(false, @"Local\Kairos.Engine", out bool first);
            if (first) return mutex;
            mutex.Dispose();
        }
        catch (UnauthorizedAccessException) { }
        return null;
    }
}

public partial class FirstRun : Window
{
    readonly KairosImport _import;
    readonly AppSettings? _source;
    bool _arabic;

    public static void ShowConflict() =>
        MessageBox.Show("يتعذر بدء الالتقاط أثناء تشغيل محرك تصوير آخر من UTA أو Kairos. يمكنك متابعة استخدام المشغّل.\n\nCapture is already in use by another UTA or Kairos instance. Playback remains available.",
            "UTA", MessageBoxButton.OK, MessageBoxImage.Information);

    public static bool Prepare(bool background)
    {
        if (File.Exists(SettingsStore.DefaultPath) || File.Exists(SettingsStore.DefaultPath + ".bak")) return true;
        if (background) return false;
        if (SettingsStore.OwnDataFolder) return true; // Isolated builds and automated tests never import a real profile.
        return new FirstRun(KairosImport.Installed).ShowDialog() == true;
    }

    internal FirstRun(KairosImport import)
    {
        InitializeComponent();
        _import = import;
        _arabic = true;
        try
        {
            if (File.Exists(import.Source))
            {
                _source = import.Read();
                Summary.Text = $"{_source.Video.Codec}   ·   {_source.Video.Fps} FPS   ·   {_source.Audio.Layout}   ·   {_source.Replay.Seconds} s";
                Folder.Text = _source.Output.Folder;
                Folder.ToolTip = Folder.Text;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException or ArgumentException) { }
        SetLanguage();
    }

    void ChangeLanguage(object sender, RoutedEventArgs e)
    {
        _arabic = !_arabic;
        SetLanguage();
    }

    void SetLanguage()
    {
        FlowDirection = _arabic ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        LanguageButton.Content = _arabic ? "English" : "العربية";
        Heading.Text = _arabic ? "مرحبًا بك في UTA" : "Welcome to UTA";
        Intro.Text = _arabic
            ? "استورد إعدادات التصوير والصوت والاختصارات ومسودات المحرر مرة واحدة. ستظهر المقاطع والصور من مجلدها الحالي دون نقلها أو نسخها."
            : "Bring in capture settings, audio tracks, hotkeys and editor drafts once. Your gallery will use the existing folder without copying or moving videos and photos.";
        Details.Visibility = ImportButton.Visibility = _source == null ? Visibility.Collapsed : Visibility.Visible;
        Replay.Content = _arabic ? "تفعيل الإعادة الفورية عند الاستيراد" : "Enable Instant Replay on import";
        Notice.Text = _arabic
            ? "الاستيراد يُبقي مصادر الصوت المحددة، بما فيها الميكروفون إن كان مضافًا. تبقى الكاميرا والتنظيف التلقائي والتشغيل مع Windows متوقفة. البدء من جديد ينشئ مكتبة مستقلة."
            : "Import keeps selected audio inputs, including the mic if configured. Camera, cleanup and Windows startup stay off. Starting fresh creates a separate library.";
        ImportButton.Content = _arabic ? "استيراد من Kairos" : "Import from Kairos";
        FreshButton.Content = _arabic ? "البدء من جديد" : "Start fresh";
        if (_source == null)
        {
            Intro.Text = File.Exists(_import.Source)
                ? (_arabic ? "تعذّرت قراءة إعدادات Kairos. يمكنك إغلاق النافذة والمحاولة لاحقًا." : "Cannot read this Kairos profile. Close this window to retry later.")
                : (_arabic ? "لم نعثر على إعدادات Kairos. ستبدأ بمكتبة مستقلة." : "No Kairos profile found. Start with a separate library.");
            Notice.Text = _arabic ? "الإعادة الفورية والميكروفون والتشغيل مع Windows متوقفة مبدئيًا." : "Instant Replay, microphone and startup with Windows are off by default.";
        }
    }

    void Import(object sender, RoutedEventArgs e) => Finish(true);
    void Fresh(object sender, RoutedEventArgs e) => Finish(false);

    async void Finish(bool migrate)
    {
        Actions.IsEnabled = LanguageButton.IsEnabled = Replay.IsEnabled = false;
        bool replay = Replay.IsChecked == true;
        string language = _arabic ? "ar" : "en";
        bool busy = true;
        void PreventClose(object? sender, System.ComponentModel.CancelEventArgs e) => e.Cancel = busy;
        Closing += PreventClose;
        try
        {
            await Task.Run(() =>
            {
                if (migrate)
                    _import.Import(SettingsStore.AppDataDir, SettingsStore.LocalDataDir, replay, language);
                else
                {
                    var fresh = SettingsStore.NewInstall();
                    fresh.General.Language = language;
                    SettingsStore.Save(SettingsStore.DefaultPath, fresh);
                }
            });
            busy = false;
            DialogResult = true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException or ArgumentException)
        {
            ErrorText.Text = _arabic ? "تعذّر حفظ ملف UTA. تحقق من صلاحية المجلد والمساحة المتاحة." : "Could not save the UTA profile. Check permissions and available space.";
            Actions.IsEnabled = LanguageButton.IsEnabled = Replay.IsEnabled = true;
        }
        finally { Closing -= PreventClose; }
    }
}
