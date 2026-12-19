namespace UTA.App;

/// <summary>Deletes clips chosen in the Clips page, to the Recycle Bin or permanently.</summary>
public static class ClipDeleter
{
    /// <summary>
    /// Returns how many clips went (each with its camera file); missing or locked files are skipped. To the Recycle Bin
    /// they go in one shell call: one question for files too big for it, and a No there keeps the rest instead of asking
    /// again for each one.
    /// </summary>
    public static int Delete(IEnumerable<string> paths, bool permanent, Action<IReadOnlyList<string>> recycle)
    {
        var clips = paths.Where(File.Exists).ToList();
        if (clips.Count == 0)
            return 0;
        if (permanent)
        {
            int deleted = 0;
            foreach (string path in clips)
            {
                try
                {
                    foreach (string file in Engine.ClipLibrary.FilesOf(path)) // its camera file goes with it
                        File.Delete(file);
                    deleted++;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                }
            }
            return deleted;
        }
        try
        {
            recycle([.. clips.SelectMany(Engine.ClipLibrary.FilesOf)]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            // Some stayed (held open, or kept at Windows's question): counted below.
        }
        return clips.Count(c => !File.Exists(c));
    }

    public static bool ConfirmRecycle(int count)
    {
        if (SideEffects.Held("recycle confirmation")) return false;
        return System.Windows.Forms.MessageBox.Show($"{Text.Get("clips.recycle")}\n{Text.Count("count.files", count)}", AppInfo.Name,
            System.Windows.Forms.MessageBoxButtons.YesNo, System.Windows.Forms.MessageBoxIcon.Question,
            System.Windows.Forms.MessageBoxDefaultButton.Button2) == System.Windows.Forms.DialogResult.Yes;
    }

    /// <summary>"Move to Recycle Bin" chosen by the user; Windows asks first if a file is too big to recycle.</summary>
    public static void Recycle(IReadOnlyList<string> paths) => RecycleBin.Send(paths, RecycleBin.UserFlags);
}
