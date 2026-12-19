using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using UTA.Settings;

namespace UTA.Foundation;

/// <summary>Read-only migration from the upstream profile. The gallery scans Output.Folder in place.</summary>
internal sealed class KairosImport(string roaming, string local)
{
    public static KairosImport Installed => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Kairos"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Kairos"));

    public string Source => Path.Combine(roaming, "settings.json");

    // Do not call SettingsStore.Load here: its corrupt-file recovery can write back to the source.
    public (VoiceSensitivity Sensitivity, int Count) ImportVoice(string target)
    {
        var sensitivity = Read(keepVoice: true).Voice.Sensitivity;
        string source = Path.Combine(roaming, "voice");
        var created = new List<string>();
        try
        {
            foreach (string prefix in new[] { "phrase", "shot" })
            {
                var names = Enumerable.Range(1, 3).Select(i => $"{prefix}{i}.wav").ToArray();
                if (names.Any(n => File.Exists(Path.Combine(target, n)))) continue;
                if (!names.All(n => new FileInfo(Path.Combine(source, n)) is { Exists: true, Length: > 44 and < 1048576, LinkTarget: null })) continue;
                foreach (string name in names)
                {
                    string from = Path.Combine(source, name);
                    if (Engine.Voice.WavFile.Read(from).Length == 0) throw new InvalidDataException();
                    Directory.CreateDirectory(target);
                    string to = Path.Combine(target, name);
                    using var output = new FileStream(to, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    created.Add(to);
                    using var input = File.OpenRead(from);
                    input.CopyTo(output);
                }
            }
            return (sensitivity, created.Count / 3);
        }
        catch
        {
            foreach (string path in created)
                try { File.Delete(path); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    public AppSettings Read(bool keepVoice = false)
    {
        var json = File.ReadAllText(Source);
        using var doc = JsonDocument.Parse(json, new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        if (doc.RootElement.ValueKind != JsonValueKind.Object ||
            !doc.RootElement.EnumerateObject().Any(p => p.Name.Equals("video", StringComparison.OrdinalIgnoreCase)
                && p.Value.ValueKind == JsonValueKind.Object))
            throw new InvalidDataException("Invalid Kairos profile.");
        var s = SettingsStore.Parse(json) ?? throw new InvalidDataException("Unreadable Kairos profile.");
        if (s.Version > AppSettings.CurrentVersion)
            throw new InvalidDataException("Unsupported settings version.");
        s.Normalize();
        s.General.StartWithWindows = s.General.CheckUpdates = false;
        s.Output.FreeLocalCopies = false;
        s.Output.MaxFolderGb = 0;
        if (!keepVoice) s.Voice = new();
        s.Camera.Enabled = false;
        // Do not repair another program's game files or change display settings during migration.
        s.Filters = new();
        s.Colours = new();
        s.Trophies = new();
        return s;
    }

    // Deliberately omit clips.txt: that list authorizes automatic deletion under the storage limit.
    static readonly string[] Preferences = ["kept.txt", "marks.txt", "track-names.json", "editor.json", "save-sound.wav"];

    public void Import(string toRoaming, string toLocal, bool enableReplay, string language)
    {
        var settings = Read();
        settings.General.Language = language;
        settings.Replay.Enabled = enableReplay;
        string target = Path.Combine(toRoaming, "settings.json");
        if (File.Exists(target) || File.Exists(target + ".bak"))
            throw new IOException("UTA already has settings.");

        var created = new List<string>();
        try
        {
            foreach (string name in Preferences)
                if (File.Exists(Path.Combine(roaming, name)))
                    Copy(Path.Combine(roaming, name), Path.Combine(toRoaming, name));

            string drafts = Path.Combine(local, "Drafts");
            if (OrdinaryDirectory(drafts))
            {
                foreach (string file in Directory.EnumerateFiles(drafts, "*.json"))
                {
                    string id = Path.GetFileNameWithoutExtension(file);
                    if (!Regex.IsMatch(id, "^[0-9a-fA-F]{32}$")) continue;
                    string draft = Path.Combine(toLocal, "Drafts", Path.GetFileName(file));
                    if (File.Exists(draft)) continue;
                    string takes = Path.Combine(drafts, "Voice", id);
                    string destination = Path.Combine(toLocal, "Drafts", "Voice", id);
                    if (OrdinaryDirectory(Path.Combine(drafts, "Voice")) && OrdinaryDirectory(takes))
                    {
                        foreach (string wav in Directory.EnumerateFiles(takes, "*.wav"))
                            if (Regex.IsMatch(Path.GetFileName(wav), @"^\d+\.wav$", RegexOptions.IgnoreCase))
                                Copy(wav, Path.Combine(destination, Path.GetFileName(wav)));
                    }
                    Copy(file, draft, takes, destination);
                }
            }

            // Commit last. Never replace a profile another process created in the meantime.
            Directory.CreateDirectory(toRoaming);
            string temp = Path.Combine(toRoaming, $"import-{Guid.NewGuid():N}.tmp");
            created.Add(temp);
            File.WriteAllText(temp, SettingsStore.Serialize(settings));
            File.Move(temp, target);
        }
        catch
        {
            foreach (string path in created)
                try { File.Delete(path); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            throw;
        }

        static bool OrdinaryDirectory(string path) => Directory.Exists(path) && !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

        void Copy(string source, string dest, string? oldTakes = null, string? newTakes = null)
        {
            if (File.Exists(dest) || File.GetAttributes(source).HasFlag(FileAttributes.ReparsePoint)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            using (var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created.Add(dest);
                using var input = File.OpenRead(source);
                if (oldTakes == null)
                    input.CopyTo(output);
                else
                {
                    var draft = JsonNode.Parse(input) ?? throw new InvalidDataException("Empty draft.");
                    Rebase(draft, oldTakes, newTakes!);
                    JsonSerializer.Serialize(output, draft);
                }
            }
            File.SetLastWriteTimeUtc(dest, File.GetLastWriteTimeUtc(source));
        }
    }

    // Only redirect references to copied narration takes. External media retain their exact paths.
    static void Rebase(JsonNode node, string from, string to)
    {
        if (node is JsonArray array)
        {
            foreach (var child in array)
                if (child != null) Rebase(child, from, to);
        }
        else if (node is JsonObject obj)
        {
            foreach (var (key, value) in obj.ToArray())
            {
                if (value is JsonValue leaf && leaf.TryGetValue<string>(out var path) &&
                    key.Equals("file", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(Path.GetDirectoryName(path), from, StringComparison.OrdinalIgnoreCase))
                    obj[key] = Path.Combine(to, Path.GetFileName(path));
                else if (value != null) Rebase(value, from, to);
            }
        }
    }
}
