using UTA.Engine.Share;

namespace UTA.Tests;

public static class SharePrivacyTests
{
    static readonly string Five = Path.Combine(AppContext.BaseDirectory, "Fixtures", "Share", "clip-h264-5tracks.mp4");

    static double Level(List<double> samples, int hz)
    {
        double x = 0, y = 0;
        for (int i = 0; i < samples.Count; i += 2)
        {
            var (s, c) = Math.SinCos(Math.PI * i * hz / 48000);
            x += samples[i] * c;
            y += samples[i] * s;
        }
        return Math.Sqrt(x*x + y*y) * 4 / samples.Count;
    }

    static void CheckAudio(string path, bool mic, double start)
    {
        var info = ClipTranscoder.Probe(path);
        Assert.Equal(1, info.AudioStreams, "No hidden tracks");
        var early = EditExportTests.Samples(path, 0, .55-start, .85-start);
        var late = EditExportTests.Samples(path, 0, 2.2-start, 2.6-start);
        Assert.True(early.Count > 10000 && late.Count > 10000, "Audio retained");
        Assert.True(Level(early, 660) < .001, "Discord removed");
        Assert.True(Level(late, 1100) < .001, "Other sounds removed");
        Assert.True(Level(late, 440) > .005, "Game retained");
        Assert.True(mic ? Level(late, 880) > .005 : Level(late, 880) < .001, "Mic matches selection");
    }

    [Test]
    public static void Only_selected_sources_survive_both_copy_and_conversion()
    {
        TestFfmpeg.Load();
        var info = ClipTranscoder.Probe(Five);
        var both = ShareAudio.Find(info);
        Assert.Equal(new ShareAudio(1, 3), both);
        foreach (bool mic in new[] { false, true })
        {
            var selected = mic ? both! : new ShareAudio(1);
            string target = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".mp4");
            try
            {
                var copy = ClipCutter.Cut(Five, target, 0, info.Duration, null, default, selection: selected);
                Assert.Equal("copy", copy.Encoder);
                CheckAudio(copy.Path, mic, 0);
                File.Delete(copy.Path);
                var plan = new SharePlan(.25, 2.6, 320, 180, null, 30, 750000, Audio: selected);
                var converted = ClipTranscoder.Transcode(Five, target, plan, long.MaxValue, null, default, encoders: ["libx264"]);
                CheckAudio(converted.Path, mic, .25);
            }
            finally { File.Delete(target); }
        }
    }

    [Test]
    public static void Reject_stale_selection_instead_of_returning_the_full_mix()
    {
        TestFfmpeg.Load();
        string target = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".mp4");
        try
        {
            try { ClipCutter.Cut(Five, target, 0, 2, null, default, selection: new ShareAudio(2)); }
            catch (ShareException) { Assert.True(!File.Exists(target), "No leaked copy"); return; }
            throw new Exception("Discord was used instead of game");
        }
        finally { File.Delete(target); }
    }
}
