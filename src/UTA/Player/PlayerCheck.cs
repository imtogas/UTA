#if PLAYER_CHECK
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace UTA.Player;

public partial class PlayerWindow
{
    readonly List<string> failures=[];
    async void RunCheck()
    {
        var dir=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","qa","player"));
        string FileIn(string name)=>Path.Combine(dir,name);
        string log=FileIn("updated.log");
        void Log(string s)=>File.AppendAllText(log,s+"\n");
        async Task Until(string label,Func<bool> test,int count=80)
        {
            while (!test() && --count>0) await Task.Delay(100);
            if(!test())throw new Exception("Timeout "+label);
            Log("PASS "+label);
        }
        async Task<string> Get(string key)
        {
            var result=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            engine!.Send(m=>result.TrySetResult(m.Get(key)));
            return await result.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        void Shot(string name)
        {
            UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)Shell.ActualWidth,(int)Shell.ActualHeight,96,96,PixelFormats.Pbgra32);
            bitmap.Render(Shell);
            var png=new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream=File.Create(FileIn(name+".png"));png.Save(stream);
        }
        try
        {
            File.WriteAllText(log,"START\n");
            if(File.Exists(FileIn("tracks-only")))
            {
                Play(new([FileIn("chapters.mkv")]));
                await Until("source",()=>state?.Time>.1 && state.Sub==1);
                engine!.Set("pause","yes");
                AddSub(FileIn("other.vtt"));
                await Until("primary",()=>state?.Sub==2);
                engine.TrackOption("secondary-sid","1");
                await Until("dual",()=>state?.Secondary==1 && state.Sub==2);
                AddSub(FileIn("captions.zip"));
                await Until("temporary",()=>state?.Sub==3);
                Play(new([FileIn("hd.mp4")]));
                await Until("separate tracks",()=>state?.Path.EndsWith("hd.mp4")==true);
                Play(new([FileIn("chapters.mkv")]));
                await Until("restored pair",()=>state is {Sub:2, Secondary:1});
                engine.Cmd("stop");
                await Until("idle released",()=>engine==null);
                Play(new([FileIn("sample.mkv")]));
                await Until("reopen",()=>state?.Time>0);
                return;
            }
            File.WriteAllText(Path.Combine(folder,"mpv.conf"),"sub-scale=1.3\n[uta-test]\nsub-scale=1.45\n");
            File.WriteAllText(Path.Combine(folder,"input.conf"),"F6 set sub-scale 1.55\n");
            File.WriteAllText(Path.Combine(folder,"scripts","check.lua"),"mp.set_property('osd-font-size','39')");
            Width=990;Height=620;
            await Task.Delay(330);
            Shot("landing");
            if(Icon==null || App.AppIconArt.Ico().Length<1000)throw new Exception("icon");
            using(var tray=App.TrayController.DrawBitmap("active"))tray.Save(FileIn("tray.png"),System.Drawing.Imaging.ImageFormat.Png);
            Log("PASS executable icon, tray and landing");
            Switch("about"); Shot("about"); HideSide();
            Play(new([FileIn("chapters.mkv")]));
            await Until("chapter list",()=>state?.Time>.2 && details?.Chapters.Length==2);
            engine!.Set("pause","yes");
            engine.TrackOption("aid","2");
            engine.TrackOption("audio-delay",".15");engine.TrackOption("sub-delay","-.1");
            await Until("per-file options",()=>state is {Audio:2, AudioDelay:.15, SubDelay:-.1});
            engine.Set("chapter","1");
            await Until("chapter seek",()=>state?.Chapter==1);
            AddSub(FileIn("other.vtt"));
            await Until("VTT",()=>state?.Sub==2);
            engine.TrackOption("secondary-sid","1");
            await Until("dual ASS + VTT",()=>state?.Secondary==1 && state.Sub==2);
            engine.Cmd("screenshot-to-file",FileIn("dual.png"),"subtitles");
            await Task.Delay(300);
            Switch("tracks");Shot("tracks");HideSide();
            AddSub(FileIn("captions.zip"));
            await Until("ZIP / SRT",()=>state?.Sub==3);
            Log("Lua "+await Get("osd-font-size"));
            var pic=new Picture{Denoise=true,Deband=true,Sharpness=.12,Preset="Custom",Custom=[Path.Combine(AppContext.BaseDirectory,"Shaders","FSRCNNX_x2_8-0-4-1.glsl")]};
            engine.Send(pic.Apply);
            engine.Cmd("frame-step");
            await Task.Delay(650);
            Log("Custom "+await Get("glsl-shaders")+" HW "+await Get("hwdec-current"));
            engine.Cmd("screenshot-to-file",FileIn("denoise.png"),"window");
            await Task.Delay(250);
            engine.Send(new Picture().Apply);
            Mini();await Task.Delay(100);Log("Mini "+Topmost);Mini();
            Play(new([FileIn("uhd.mp4")]));
            await Until("HDR detected",()=>state?.Time>0 && details?.Info.Contains("Source   HDR")==true);
            engine.Set("pause","yes");Log(details!.Info);
            engine.Send(new Picture{Sdr=true,Tone="bt.2390"}.Apply);
            engine.Cmd("frame-step");
            await Until("BT.2390 mapped to SDR",()=>details!.Info.Contains("Output   SDR") && details.Info.Contains("bt.2390"));
            Log(details!.Info);
            Play(new([FileIn("chapters.mkv")]));
            await Until("per-file delay restored",()=>state is {Audio:2, AudioDelay:.15, SubDelay:-.1} && state.Path.EndsWith("chapters.mkv"));
        }
        catch(Exception e){failures.Add(e.ToString());}
        finally
        {
            foreach(string s in failures)Log("ERROR "+s);
            Log("DONE "+failures.Count);
            Close();
        }
    }
}
#endif
