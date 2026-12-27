using System.Text.Json;
using Microsoft.Win32;
using System.Diagnostics;

namespace UTA.Player;

internal static class LocalFiles
{
    public static string Root => Path.Combine(Settings.SettingsStore.LocalDataDir,"Player");
    public static readonly string[] Video = ".mkv .mp4 .avi .mov .webm .m4v .wmv .mpg .mpeg .ts .m2ts .mts .ogm .ogv .vob .flv .asf .3gp .mxf .divx .mka .mp3 .flac .wav .aac .opus .m4a".Split(' ');
    public static readonly string[] Sub = ".srt .ass .ssa .vtt .sub .idx .sup .smi .lrc .ttml .zip".Split(' ');
    public static T Read<T>(string path) where T:new()
    {
        try { if (File.Exists(path)) return JsonSerializer.Deserialize<T>(File.ReadAllBytes(path)) ?? new T(); }
        catch (Exception e) when(e is IOException or UnauthorizedAccessException or JsonException) { }
        return new T();
    }

    public static void Write<T>(string path,T value)
    {
        string temp=path+"."+Environment.ProcessId+".tmp";
        File.WriteAllBytes(temp,JsonSerializer.SerializeToUtf8Bytes(value));
        File.Move(temp,path,true);
    }

    // Only offered by a deliberate click. Windows owns UserChoice and asks the user for each association.
    public static void Register(bool show=true)
    {
        string id=AppInfo.WindowsAppId+".Player", name=AppInfo.Name+(AppInfo.IsPortable?" Player (Portable)":" Player"), caps=@"Software\"+AppInfo.WindowsProfile+@"\Capabilities";
        string exe=Environment.ProcessPath!;
        void Put(string path,string key,string value)
        {
            using var k=Registry.CurrentUser.CreateSubKey(path);
            k.SetValue(key,value);
        }
        string type=@"Software\Classes\"+id;
        Put(type,"","UTA Video");
        Put(type+@"\DefaultIcon","",$"\"{exe}\",0");
        Put(type+@"\shell\open\command","",$"\"{exe}\" --player \"%1\"");
        Put(caps,"ApplicationName",name);
        Put(caps,"ApplicationDescription","UTA Player · Local video playback");
        Put(caps,"ApplicationIcon",$"\"{exe}\",0");
        foreach(string ext in Video.TakeWhile(ext=>ext!=".mka")) Put(caps+@"\FileAssociations",ext,id);
        Put(@"Software\RegisteredApplications",name,caps);
        if(show) Process.Start(new ProcessStartInfo("ms-settings:defaultapps?registeredAppUser="+Uri.EscapeDataString(name)){UseShellExecute=true});
    }
}

internal record Mark(string Path,long Stamp,double Position,double Duration,DateTime Updated);
internal sealed class ProgressStore(string folder)
{
    readonly string file=Path.Combine(folder,"progress.json");
    public List<Mark> Read() => LocalFiles.Read<List<Mark>>(file);
    public double Resume(string path,double duration)
    {
        if (!File.Exists(path)) return 0;
        var mark=Read().FirstOrDefault(x=>string.Equals(x.Path,path,StringComparison.OrdinalIgnoreCase)
            && x.Stamp==File.GetLastWriteTimeUtc(path).Ticks);
        return mark!=null && mark.Position<duration-0.5 ? mark.Position : 0;
    }
    public void Clear(string path)=>Mark(path,0,0);
    public void Mark(string path,double position,double duration)
    {
        if (!Path.IsPathFullyQualified(path)) return;
        try
        {
            var items=Read();
            items.RemoveAll(x=>string.Equals(x.Path,path,StringComparison.OrdinalIgnoreCase));
            if (position>0.4 && position<duration-0.5)
                items.Insert(0,new(path,File.GetLastWriteTimeUtc(path).Ticks,position,duration,DateTime.UtcNow));
            LocalFiles.Write(file,items.Take(500));
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { AppLog.Write(folder,ex.Message); }
    }
}

internal static class AppLog
{
    public static void Write(string dir,string text)
    {
        try
        {
            string path=Path.Combine(dir,"player.log");
            if (new FileInfo(path) is {Exists:true,Length:>524288}) File.Move(path,path+".old",true);
            File.AppendAllText(path,DateTime.Now.ToString("s")+" "+text+"\n");
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException) { }
    }
}

internal sealed class PlayerPrefs
{
    public string StartupPage {get;set;}="home";
    public bool StartMinimized {get;set;}
    public bool StartInTray {get;set;}
    public bool AutoStartCapture {get;set;}
    public DateTime UpdateReminderUtc {get;set;}
    public string DeferredVersion {get;set;}="";
    public bool CheckForUpdates {get;set;}=true;
    public bool AutoEnableReplay {get;set;}
    public bool MinimizeToTray {get;set;}
    public bool CloseToTray {get;set;}
    public bool SidebarCollapsed {get;set;}
    public int PosterWidth {get;set;}=150;
    public bool Arabic {get;set;}=true;
    public double Volume {get;set;}=70;
    public bool Mute {get;set;}
    public bool Next {get;set;}=true;
    public bool AutoSkipIntro {get;set;}
    public bool Resume {get;set;}=true;
    public bool SeekPreview {get;set;}=true;
    public bool ArabicFirst {get;set;}=true;
    public string AudioLanguage {get;set;}="";
    public string AudioOutput {get;set;}="";
    public double AudioDelay {get;set;}
    public double SubtitleDelay {get;set;}
    public double? SubtitleScale {get;set;}
    public double? SubtitlePosition {get;set;}
    public double PlaybackSpeed {get;set;}=1;
    public string SubtitleLanguage(string? work=null)
    {
        var codes=(work??Languages).Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
        if(!ArabicFirst && work is null && Languages=="ara,ar,eng,en")return "eng,en,ara,ar";
        return string.Join(",",(ArabicFirst?new[]{"ara","ar"}.Concat(codes):codes).Distinct(StringComparer.OrdinalIgnoreCase));
    }
    public string Languages {get;set;}="ara,ar,eng,en";
    public string SubtitleFolder {get;set;}="";
    public string Font {get;set;}="";
    public string Color {get;set;}="";
    public string Outline {get;set;}="";
    public string Background {get;set;}="";
    public string AssOverride {get;set;}="no";
    public bool SubtitleBold {get;set;}
    public string NormalizedAssOverride()=>AssOverride is "yes" or "force" or "strip"?AssOverride:"no";
    public static double ClampSubtitleScale(double value)=>Math.Round(Math.Clamp(value,.5,3),2);
    public static double ClampSubtitlePosition(double value)=>Math.Round(Math.Clamp(value,0,150));
    public string Hardware {get;set;}="auto-safe";
    public Dictionary<string,Picture> Pictures {get;set;}=new();
    public Picture For(string category)
    {
        if (!Pictures.TryGetValue(category,out var picture)) Pictures[category]=picture=new();
        return picture;
    }
}

internal sealed class Picture
{
    public static readonly string[] Presets=["Original","Anime4K Performance","Anime4K Balanced","Anime4K High","Anime4K Ultra","Cinema","Custom"];
    public string Preset {get;set;}="Original";
    public string[] Custom {get;set;}=[];
    public int Brightness {get;set;}
    public int Contrast {get;set;}
    public int Saturation {get;set;}
    public double Sharpness {get;set;}
    public bool Deband {get;set;}
    public bool Denoise {get;set;}
    public string Scale {get;set;}="spline36";
    public string Tone {get;set;}="auto";
    public bool Sdr {get;set;}

    public string[] Shaders()
    {
        int mode=Array.IndexOf(Presets,Preset);
        if (mode==6) return Custom;
        if (mode is <1 or >4) return [];
        string size=mode switch {1=>"S",2=>"M",3=>"L",_=>"VL"};
        List<string> chain=["Clamp_Highlights","Restore_CNN_"+size,"Upscale_CNN_x2_"+size];
        if(mode>=3) chain.AddRange(["AutoDownscalePre_x2","AutoDownscalePre_x4","Upscale_CNN_x2_"+(mode==4?"M":"S")]);
        return chain.Select(s=>Path.Combine(AppContext.BaseDirectory,"Shaders","Anime4K_"+s+".glsl")).ToArray();
    }
    public void Apply(Mpv m)
    {
        var shaders=Shaders();
        // A GPU pass keeps D3D11 frames on the device instead of feeding them to a CPU filter.
        if (Denoise) shaders=[Path.Combine(AppContext.BaseDirectory,"Shaders","Anime4K_Denoise_Bilateral_Mean.glsl"),..shaders];
        if (shaders.Any(s=>!File.Exists(s))) throw new FileNotFoundException("GLSL · "+shaders.First(s=>!File.Exists(s)));
        m.Set("glsl-shaders",string.Join(';',shaders));
        m.Set("deband",Deband?"yes":"no");
        m.Set("scale",Scale);
        m.Set("sharpen",Mpv.F(Sharpness));
        m.Set("brightness",Brightness.ToString());
        m.Set("contrast",Contrast.ToString());
        m.Set("saturation",Saturation.ToString());
        m.Set("tone-mapping",Tone);
        m.Set("target-colorspace-hint",Sdr?"no":"auto");
        m.Set("target-trc",Sdr?"bt.1886":"auto");
        m.Set("target-prim",Sdr?"bt.709":"auto");
    }
    public Picture Copy()
    {
        var copy=(Picture)MemberwiseClone();
        copy.Custom=[..Custom];
        return copy;
    }
    internal Picture Select(string preset)=>new(){
        Preset=preset,Custom=[..Custom],Tone=Tone,Sdr=Sdr,
        Deband=preset=="Cinema",Sharpness=preset=="Cinema"?.12:0,
        Scale=preset=="Cinema"?"ewa_lanczossharp":"spline36"
    };
    internal string NextAnimeQuality()=>Preset switch{
        "Anime4K Performance"=>"Anime4K Balanced","Anime4K Balanced"=>"Anime4K High",
        "Anime4K High"=>"Anime4K Ultra","Anime4K Ultra"=>"Original",_=>"Anime4K Performance"
    };
}
