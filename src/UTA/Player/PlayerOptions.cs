using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace UTA.Player;

public partial class PlayerWindow
{
    Picture? titlePicture;
    Picture ActivePicture=>titlePicture??prefs.For(category);
    readonly System.Windows.Threading.DispatcherTimer pictureSave=new(){Interval=TimeSpan.FromMilliseconds(400)};
    void FlushPicture()
    {
        if(!pictureSave.IsEnabled)return;
        pictureSave.Stop();
        try{if(titlePicture!=null)currentPlan?.StorePicture(titlePicture);}
        catch(Exception ex){Error(ex.Message);}
    }
    void SaveSliders()
    {
        if(titlePicture==null)return;
        pictureSave.Stop();pictureSave.Start();
    }
    void PictureChanged(){SaveSliders();FlushPicture();ApplyPicture();}
    void SelectQuality(string preset)
    {
        var picture=ActivePicture.Select(preset);
        if(titlePicture!=null)titlePicture=picture;
        else prefs.Pictures[category]=picture;
        PictureChanged();
    }
    void ApplyPicture()
    {
        var copy=ActivePicture.Copy();
        engine?.Send(copy.Apply);
    }
    void PictureSelection()
    {
        string[] categories=["general","anime","movies","series"];
        if(titlePicture!=null && currentPlan is {} plan)
        {
            Label(L("التعديلات تُحفظ لهذا العمل فقط","Changes apply to this title only"),true);
            Row(L("استخدام إعدادات الفئة","Use category defaults"),()=>{
                pictureSave.Stop();plan.StorePicture(null);
                titlePicture=prefs.For(category).Copy();ApplyPicture();DrawPane();
            });
        }
        else Choice(L("ملف المحتوى","Content profile"),
            [L("عام","General"),L("أنمي","Anime"),L("أفلام","Movies"),L("مسلسلات","Series")],
            Array.IndexOf(categories,category),i=>{category=categories[i];ApplyPicture();DrawPane();});
        var picture=ActivePicture;
        Choice(L("تحسين الصورة","Picture preset"),Picture.Presets,Array.IndexOf(Picture.Presets,picture.Preset),i=>{
            SelectQuality(Picture.Presets[i]);DrawPane();
        },true,"sparkle");
        Label(PresetDescription(picture.Preset));
    }
    void ImagePane()
    {
        PictureSelection();
        var picture=ActivePicture;
        if(picture.Preset=="Custom")
        {
            foreach(string path in picture.Custom) Label(Path.GetFileName(path),true);
            Row("FSRCNNX   ·   2×",()=>{
                picture.Custom=[Path.Combine(AppContext.BaseDirectory,"Shaders","FSRCNNX_x2_8-0-4-1.glsl")];
                PictureChanged(); DrawPane();
            });
            Row(L("اختيار ملفات GLSL","Select GLSL shaders"),()=>{
                var paths=Pick("Shaders|*.glsl;*.hook");
                if(paths.Length>0){picture.Custom=paths;PictureChanged();DrawPane();}
            });
            Row(L("مسح القائمة","Clear chain"),()=>{picture.Custom=[];PictureChanged();DrawPane();});
        }
        if(picture.Preset.StartsWith("Anime4K"))
            Label(L("يختلف تأثير التكبير باختلاف دقة المصدر وحجم العرض.","Upscaling depends on the source and display size."));
        Row(TitleFor("info"),()=>Switch("info"));
        string[] scale=["bilinear","bicubic","spline36","lanczos","ewa_lanczossharp"];
        Choice(L("التحجيم","Scaling"),scale,Array.IndexOf(scale,picture.Scale),i=>{picture.Scale=scale[i];SaveSliders();engine?.Set("scale",scale[i]);},true);
        Flag(L("تنعيم التدرجات","Debanding"),picture.Deband,v=>{picture.Deband=v;SaveSliders();engine?.Set("deband",v?"yes":"no");});
        Flag(L("تقليل التشويش","Denoising"),picture.Denoise,v=>{picture.Denoise=v;PictureChanged();});
        Range(L("الحدّة","Sharpening"),0,1,.05,picture.Sharpness,v=>{picture.Sharpness=v;SaveSliders();engine?.Set("sharpen",Mpv.F(v));});
        Range(L("السطوع","Brightness"),-100,100,1,picture.Brightness,v=>{picture.Brightness=(int)v;SaveSliders();engine?.Set("brightness",Mpv.F(v));});
        Range(L("التباين","Contrast"),-100,100,1,picture.Contrast,v=>{picture.Contrast=(int)v;SaveSliders();engine?.Set("contrast",Mpv.F(v));});
        Range(L("التشبع","Saturation"),-100,100,1,picture.Saturation,v=>{picture.Saturation=(int)v;SaveSliders();engine?.Set("saturation",Mpv.F(v));});
        string[] tones=["auto","bt.2390","spline","reinhard","hable","clip"];
        Choice("HDR · Tone mapping",tones,Array.IndexOf(tones,picture.Tone),i=>{picture.Tone=tones[i];PictureChanged();},true);
        Flag(L("تحويل HDR إلى SDR","Force SDR output"),picture.Sdr,v=>{picture.Sdr=v;PictureChanged();});
        if(titlePicture==null)Label(L("يحفظ المشغّل تعديلات كل فئة. افتح الفئة المناسبة عند المشاهدة.","Changes are saved per category. Select your category when watching."));
    }

    static void OpenPath(string path)=>Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
    bool Trust()=>WorkspaceDialog.Show(this,L("قد تنفّذ إعدادات mpv والسكربتات أوامر محلية. استورد ملفات موثوقة فقط. هل تريد المتابعة؟","Configuration and scripts can run local commands. Continue only with trusted files."),prefs.Arabic);
    void Import()
    {
        var files=Pick("mpv|mpv.conf;input.conf;*.lua;*.glsl;*.hook");
        if(files.Length==0||!Trust())return;
        foreach(string f in files)
        {
            string name=Path.GetFileName(f);
            string? dir=Path.GetExtension(f).ToLowerInvariant() switch{
                ".lua"=>"scripts",".glsl" or ".hook"=>"shaders",
                ".conf" when name.ToLowerInvariant() is "mpv.conf" or "input.conf"=>"",_=>null};
            if(dir==null)continue;
            string to=Path.Combine(folder,dir,name);
            if(to.Equals(f,StringComparison.OrdinalIgnoreCase))continue;
            if(File.Exists(to))
            {
                if(!WorkspaceDialog.Show(this,L("حفظ نسخة احتياطية واستبدال ","Back up and replace ")+name+"?",prefs.Arabic))continue;
                File.Copy(to,to+"."+DateTime.UtcNow.Ticks+".bak");
            }
            File.Copy(f,to,true);
        }
        Note(L("أعد فتح المشغل لتطبيق الملفات المستوردة","Reopen Player to load imported files"));
    }
    TextBox Entry(string title)
    {
        Label(title);
        var input=new TextBox{FlowDirection=FlowDirection.LeftToRight};
        SettingsTarget.Children.Add(input);
        return input;
    }
    void AdvancedPane()
    {
        Row(L("الإعدادات الأساسية","Basic settings"),()=>Switch("basic"));
        Row(L("اختيار مخرج صوت للمشغّل","Choose a Player audio output"),()=>Switch("output"));
        Row("Capture & Studio",()=>{
            if(System.Threading.Mutex.TryOpenExisting(@"Local\Kairos.Engine",out var lease))
            {
                lease.Dispose();
                Note(L("محرك التسجيل مستخدم في Stable أو Kairos. المشغّل متاح بشكل مستقل.","Stable or Kairos is using capture. Player remains available."));
                return;
            }
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!,"--capture"){UseShellExecute=false});
        });
        string[] modes=["auto-safe","d3d11va","nvdec","auto-copy","no"];
        Choice("Hardware Decoding",modes,Array.IndexOf(modes,prefs.Hardware),i=>{prefs.Hardware=modes[i];engine?.Set("hwdec",prefs.Hardware);},true);
        Row(TitleFor("view"),()=>Switch("view"));
        Row(L("فتح مجلد إعدادات mpv","Open mpv configuration"),()=>OpenPath(folder));
        Row(L("استيراد إعدادات أو سكربت","Import config or scripts"),Import);
        Label("mpv.conf   ·   input.conf   ·   scripts/*.lua   ·   shaders/*.glsl");
        var profile=Entry(L("ملف تعريف mpv","mpv profile"));
        Row(L("تطبيق الملف","Apply profile"),()=>{if(profile.Text.Trim()!="")engine?.Cmd("apply-profile",profile.Text.Trim());});
        var property=Entry(L("خاصية mpv مثل sub-scale","mpv property, e.g. sub-scale"));
        var value=Entry(L("القيمة","Value"));
        Pair(L("قراءة","Read"),()=>{
            string key=property.Text.Trim();
            engine?.Send(m=>{string v=m.Get(key);Post(()=>value.Text=v);});
        },L("تعيين","Set"),()=>{
            if(property.Text.Trim()!="")engine?.Set(property.Text.Trim(),value.Text);
        });
        var filter=Entry("vf   ·   lavfi=[hflip]");
        Row(L("إضافة فلتر فيديو","Add video filter"),()=>{if(filter.Text.Trim()!="")engine?.Cmd("vf","add",filter.Text);});
        Row(L("تطبيقات Windows الافتراضية","Windows default apps"),()=>{
            if(WorkspaceDialog.Show(this,L("إضافة مشغّل UTA إلى قائمة التطبيقات ثم فتح إعدادات Windows لتختار بنفسك؟","Register UTA Player as an option and open Windows Settings for your choice?"),prefs.Arabic))LocalFiles.Register();
        });
        Row(TitleFor("about"),()=>Switch("about"));
    }

    void OutputPane()
    {
        Row(L("الإعدادات الأساسية","Basic settings"),()=>Switch("basic-audio"));
        Label(L("إذا كان لديك مخرج منفصل، وجّه إليه المشغّل. في مزج التصوير أضف هذا المخرج أو اتركه خارج مصادر التسجيل.",
            "With a separate playback device, route Player to it. Add or omit that output in the Capture audio mixer."));
        Row(L("استخدام المخرج التلقائي","Use automatic output"),()=>{
            prefs.AudioOutput="";engine?.Set("audio-device","auto");
        });
        if(engine==null){Label(L("افتح فيديو لعرض المخارج المتاحة.","Open a video to list available outputs."));return;}
        engine.Send(m=>{
            var devices=new List<(string Name,string Label)>();
            for(int i=0;i<Math.Clamp(m.Int("audio-device-list/count"),0,48);i++)
            {
                string name=m.Get($"audio-device-list/{i}/name");
                if(name!="")devices.Add((name,m.Get($"audio-device-list/{i}/description")));
            }
            Post(()=>{
                if(pane!="output")return;
                if(devices.Count==0)Label(L("لا توجد مخارج قابلة للاختيار","No selectable outputs"));
                else Choice(L("مخرج المشغّل فقط","Player output only"),devices.Select(d=>d.Label==""?d.Name:d.Label).ToArray(),
                    devices.FindIndex(d=>d.Name==(prefs.AudioOutput==""?"auto":prefs.AudioOutput)),i=>{
                        prefs.AudioOutput=devices[i].Name;engine?.Set("audio-device",prefs.AudioOutput);
                    });
            });
        });
    }
    void AboutPane()
    {
        SettingsTarget.Children.Add(new Image{Source=new System.Windows.Media.Imaging.BitmapImage(
            new Uri("pack://application:,,,/UTA;component/Assets/Branding/UTA-Mark.png")), Height=90,Margin=new(0,10,0,0)});
        foreach(string line in new[]{"U  T  A","Every moment has a rhythm.","Gaming & Entertainment Suite","v"+AppInfo.Version})
        {
            var t=Label(line,true);
            t.FlowDirection=FlowDirection.LeftToRight;t.HorizontalAlignment=HorizontalAlignment.Center;
            t.Margin=new(0,6,0,0);
            if(line=="U  T  A"){ t.FontSize=25;t.FontWeight=FontWeights.Bold; }
            if(line.StartsWith("Every"))t.Foreground=Brush("#65F6BF");
        }
        Label("Acknowledgements",true);
        Label("Capture & Studio based on Kairos by BasilForge & contributors.").FlowDirection=FlowDirection.LeftToRight;
        Row("Third-party Licenses",()=>{
            string root=AppContext.BaseDirectory;
            SettingsTarget.Children.Clear();
            Row("←   UTA",AboutReset);
            var files=new[]{"THIRD_PARTY_LICENSES.md","LICENSE","THIRD-PARTY-NOTICES.md"}.Select(n=>Path.Combine(root,n))
                .Concat(Directory.EnumerateFiles(Path.Combine(root,"licenses"),"*",SearchOption.AllDirectories).Order()).ToArray();
            var read=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,FlowDirection=FlowDirection.LeftToRight,
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Height=345,Text=File.ReadAllText(files[0])};
            Choice("Licenses",files.Select(f=>Path.GetRelativePath(root,f)).ToArray(),0,i=>read.Text=File.ReadAllText(files[i]),true);
            SettingsTarget.Children.Add(read);
        });
        Row("Save Diagnostic Report",async ()=>{
            try
            {
                var status=System.Text.Json.JsonSerializer.Serialize(new{player=AppInfo.Version,video=details?.Info});
                var zip=await Task.Run(()=>Ui.Report.Save(Settings.SettingsStore.AppDataDir,
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),DateTime.Now,status));
                Note(zip,6000);
            }
            catch(Exception ex){Error(ex.Message);}
        },true);
        void AboutReset(){ DrawPane(); Scroll.ScrollToTop(); }
    }
}
