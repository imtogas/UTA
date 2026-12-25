using UTA.Player;

namespace UTA.Tests;

public static class SubtitleSyncTests
{
    [Test]
    public static void Only_transient_seek_diagnostics_can_be_deferred()
    {
        var filter=new SeekDiagnostics();
        Assert.True(!filter.Defer("av1: Missing Sequence Header.",0),"Normal playback errors visible");
        filter.Seek(1000);
        Assert.True(!filter.Defer("playback error",1100),"Fatal error visible");
        Assert.True(filter.Defer("av1: Failed to read packet.",1120),"Seek packet");
        Assert.True(filter.Defer("av1: Missing Sequence Header.",1130),"Seek header");
        filter.Restart();
        Assert.True(filter.Poll(1200,true,35)==null,"Wait for clock");
        Assert.True(filter.Poll(1550,true,35.3) is {Recovered:true,Count:2},"Recovered");
        filter.Seek(3000);
        filter.Defer("hevc: Error constructing the frame RPS.",3070);
        Assert.True(filter.Poll(5600,false,0) is {Recovered:false},"Stalled seek is reported");
    }

    [Test]
    public static void Full_dialogue_and_text_follow_the_selected_track()
    {
        var folder=Environment.GetEnvironmentVariable("UTA_PLAYER_FIXTURES");
        if(folder==null)Assert.Skip("Requires local fixtures");
        TestFfmpeg.Load();
        var video=Path.Combine(folder!,"sample.mkv");
        var srt=Path.Combine(Path.GetTempPath(),"long.srt");
        File.WriteAllText(srt,"1\n02:17:56,300 --> 02:18:00,000\nمرحبا\n");
        Track[] rows=[new(1,"embedded",Stream:3),new(2,"external",External:Path.Combine(folder!,"other.srt")),
            new(3,"ASS",External:Path.Combine(folder!,"test.ass")),new(4,"long",External:srt)];
        var cues=rows.Select(track=>SubtitleReader.Read(video,track,12,0,default,true)).ToArray();
        Assert.True(cues[0].Lines.Any(c=>c.Text.Contains("ترجمة")),"Embedded ASS");
        Assert.True(cues[1].Lines.Any(c=>c.Text.Contains("اختبار")),"Arabic SRT");
        Assert.True(cues[2].Lines.Any(c=>c.Text.Contains("ترجمة")),"External ASS");
        Assert.True(cues[3].Lines.Single().Start>8200,"Late dialogue");
        if(Environment.GetEnvironmentVariable("UTA_LARGE_SYNC_SAMPLE") is { } movie){
            for(int i=1;i<30;i++){
                var track=new Track(1,"test",Stream:i);
                var preview=SubtitleReader.Read(movie,track,7450,3600,default);
                if(!preview.Partial)continue;
                var timer=System.Diagnostics.Stopwatch.StartNew();
                var full=SubtitleReader.Read(movie,track,7450,3600,default,true);
                if(full.Lines.Count==0)continue;
                Console.WriteLine($"Preview {preview.Lines.Count}, full {full.Lines.Count}, first {full.Lines.First().Start}, last {full.Lines.Last().Start}, scan {timer.Elapsed}");
                Assert.True(!full.Partial&&full.Lines.Count>preview.Lines.Count&&full.Lines.First().Start<600&&full.Lines.Last().Start>6300,"Full movie transcript");
                return;
            }
            throw new Exception("No usable track");
        }
        Assert.Equal("Hello, world",SubtitleReader.Plain(@"0,0,Default,,0,0,0,,{\b1}Hello,\Nworld",true));
    }
}
