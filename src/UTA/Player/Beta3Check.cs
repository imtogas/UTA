#if PLAYER_CHECK
using System.Diagnostics;
using System.IO.Compression;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UTA.Library;

namespace UTA.Player;

public partial class PlayerWindow
{
    async void WaitForIsolationCheck()
    {
        var qa=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","qa","player"));
        Play(new([Path.Combine(qa,"sample.mkv")]));
        for(int i=0;i<60 && state is not {Time:>0};i++)await Task.Delay(100);
        if(state is {Time:>0} && VideoActive)File.WriteAllText(Path.Combine(qa,"isolation-"+Environment.ProcessId+".ready"),"playing");
        else Close();
    }

    async void CheckBeta3()
    {
        var qa=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","qa","player"));
        string log=Path.Combine(qa,"beta3.log");
        File.WriteAllText(log,"START\n");
        void Log(string line)=>File.AppendAllText(log,line+"\n");
        void Pass(bool success,string name)
        {
            Log((success?"PASS ":"FAIL ")+name);
            if(!success)failures.Add(name);
        }
        async Task WaitFor(string name,Func<bool> predicate)
        {
            for(int i=0;i<65&&!predicate();i++)await Task.Delay(90);
            if(!predicate())throw new InvalidOperationException(name);
            Log("PASS "+name);
        }
        void PictureOf(string name)
        {
            UpdateLayout();
            var bitmap=new RenderTargetBitmap((int)Shell.ActualWidth,(int)Shell.ActualHeight,96,96,PixelFormats.Pbgra32);
            bitmap.Render(Shell);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var output=File.Create(Path.Combine(qa,name+".png"));encoder.Save(output);
        }
        using var proc=Process.GetCurrentProcess();
        string Memory()
        {
            proc.Refresh();
            return $"{proc.WorkingSet64/1048576} MiB working set / {proc.PrivateMemorySize64/1048576} MiB private / CPU {proc.TotalProcessorTime.TotalSeconds:0.00}s";
        }
        try
        {
            var hub=EnsureHub();
            string media=Path.Combine(folder,"sample.mkv");
            File.Copy(Path.Combine(qa,"chapters.mkv"),media);
            using(var db=new Catalog(Path.Combine(folder,"isolated")))
            {
                string key=Path.Combine(folder,"test-title.mkv");
                var source=new ViewingHistory(db,folder);
                db.Put(key,new Viewed(20,120,false,DateTime.UtcNow));
                source.Migrate();
                Pass(db.Get<WatchEvent>(key)?.Seconds==20,"history migration");
                source.Delete([key]);source.Migrate();
                Pass(db.Get<WatchEvent>(key)==null && db.Get<Viewed>(key)?.Seconds==20,"delete keeps resume and does not reimport");
                source.Log(key,24,120,false);
                source.Continue(key,true);
                Pass(db.Get<Viewed>(key) is {ContinueHidden:true,Seconds:24},"remove continue keeps resume");
                source.Mark(key,true,120);source.Mark(key,false,120);
                Pass(db.Get<Viewed>(key) is {Done:false,Seconds:24},"watched controls preserve position");
                source.Reset(key);
                Pass(db.Get<Viewed>(key)==null&&db.Get<WatchEvent>(key)!=null,"reset does not delete history");
                source.Log(key,25,120,false);
                source.Clear();Pass(db.Get<Viewed>(key)?.Seconds==25&&db.All<WatchEvent>().Count==0,"clear all preserves resume");
                var token=new MetadataToken(folder);
                token.Save("uta-dpapi-test-value");
                Pass(token.Read()=="uta-dpapi-test-value"&& !File.ReadAllText(Path.Combine(folder,"credentials","tmdb.bin")).Contains("uta-dpapi-test-value"),"DPAPI storage");
                var archive=Vault.NewName(folder,"credentials-test");
                Vault.Export(db,folder,archive);
                using(var zip=ZipFile.OpenRead(archive))Pass(!zip.Entries.Any(e=>e.FullName.Contains("tmdb",StringComparison.OrdinalIgnoreCase)),"credential omitted from backup");
                token.Forget();Pass(!token.Stored,"forget credential");
                db.Put("anime|test",new Work{Issue=FetchIssue.ArtworkUnavailable,Failures=2,Checked=DateTime.UtcNow,Poster="local.jpg"});
                Metadata.Refresh(db,["anime|test"]);
                var work=db.For("anime|test");
                Pass(work.Failures==0&&work.Checked==default&&work.Poster=="local.jpg","metadata refresh retains corrections");
            }
            Pass(Metadata.Rating("82.7%")=="8.3/10" && Metadata.Rating("8.4")=="8.4/10","normalized ratings");
            Pass(MediaName.Display("Aldnoah.Zero (2014) [1080p x265 HEVC 10bit BluRay Dual Audio AAC]")=="Aldnoah.Zero","clean display name");
            Pass(MediaName.Parse("Title.S02E04.1080p.mkv","series").Slot=="S02E04","episode identity preserved");
            Pass(SeekFraction(0,600)==0 && SeekFraction(300,600)==.5 && SeekFraction(600,600)==1,"seek bar hit geometry");

            hub.Open("home");PictureOf("beta3-home");
            Log("MEASURE idle "+Memory());
            var sample=Path.Combine(qa,"sample.mkv");
            Play(new([media]));
            await WaitFor("mpv video loaded",()=>state?.Duration>4&&state.Path==media);
            engine!.Set("pause","yes");
            engine.TrackOption("audio-delay","0.15");
            engine.TrackOption("sub-delay","0.2");
            UpdateLayout();JumpTo(SeekAt(Seek.ActualWidth*.32));
            await WaitFor("seek point and time offsets",()=>state is {Time:>2,AudioDelay:.15,SubDelay:.2});
            Full();UpdateLayout();JumpTo(SeekAt(Seek.ActualWidth*.67));
            await WaitFor("fullscreen seek point and offsets",()=>state is {Time:>5,AudioDelay:.15,SubDelay:.2});
            Full();
            Switch("basic");PictureOf("beta3-basic");
            Switch("basic-audio");Switch("basic-playback");Switch("advanced");Switch("image");HideSide();
            int count=failures.Count;
            engine.Send(m=>new Picture{Preset="Custom",Custom=[Path.Combine(folder,"missing.glsl")]}.Apply(m));
            await WaitFor("bad shader reported",()=>failures.Count>count);
            failures.RemoveAll(x=>x.StartsWith("GLSL"));
            Pass(engine.Worker?.IsCompleted==false&&state?.Path==media,"video remains open after shader failure");
            Log("MEASURE playing "+Memory());
            Navigate("history");
            await WaitFor("close saves, releases MPV and opens history",()=>engine==null&&!VideoActive&&hub.IsVisible);
            PictureOf("beta3-history");
            Log("MEASURE after close "+Memory());

            string broken=Path.Combine(folder,"broken.mkv");
            File.WriteAllText(broken,"fixture with no container");
            Play(new([broken]));
            await WaitFor("invalid file released",()=>!VideoActive);
            failures.RemoveAll(x=>x.Contains("playback error",StringComparison.Ordinal)||x=="Failed to recognize file format.");
            string wrongSub=Path.Combine(folder,"bad.ass");
            File.WriteAllText(wrongSub,"This fixture is not a subtitle");
            Play(new([media]));
            await WaitFor("reopen for subtitle failure",()=>state?.Path==media);
            count=failures.Count;
            engine!.AddSubtitle(wrongSub);
            await WaitFor("invalid subtitle reported",()=>failures.Count>count);

            Pass(engine.Worker?.IsCompleted==false&&state?.Path==media,"video remains open after invalid subtitle");
            Navigate("home");await WaitFor("return after bad subtitle",()=>engine==null&&!VideoActive);
            failures.RemoveAll(x=>x.Contains("sub-add",StringComparison.OrdinalIgnoreCase)||
                x.StartsWith("Can not open external file ",StringComparison.Ordinal)&&x.Contains(wrongSub,StringComparison.Ordinal));
            for(int i=0;i<3;i++)
            {
                Play(new([sample]));
                await WaitFor("reopen "+(i+1),()=>state?.Path==sample&&VideoActive);
                Navigate("home");
                await WaitFor("release "+(i+1),()=>engine==null&&!VideoActive&&hub.IsVisible);
                Log("MEASURE release "+(i+1)+" "+Memory());
            }
        }
        catch(Exception ex){failures.Add(ex.ToString());}
        finally
        {
            foreach(string fail in failures)Log("ERROR "+fail);
            Log("DONE "+failures.Count);
            Close();
        }
    }
}
#endif
