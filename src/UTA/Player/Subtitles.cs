using System.IO.Compression;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;
using UTA.Ui;

namespace UTA.Player;

// The player reports state asynchronously. Repeated keys and pane redraws must
// use the last requested size until mpv catches up, without masking later script changes.
internal sealed class SubtitleSizeRequest
{
    double? pending;
    long expires;
    public void Request(double value,long now){pending=value;expires=now+1000;}
    public void Observe(double scale,bool changedFile)
    {
        if(changedFile || pending is double target && Math.Abs(target-scale)<.001)pending=null;
    }
    public double Current(double? reported,double? saved,long now)=>
        pending is double target && now<expires?target:reported??saved??1;
}

internal sealed record TrackSelection(string Path,long Stamp)
{
    public Dictionary<string,string> Options {get;init;}=new();
    public List<string> External {get;init;}=[];
}

// The same filename in another release is not evidence that subtitle offsets match.
internal sealed class TrackStore(string folder)
{
    readonly string file=Path.Combine(folder,"tracks.json");
    public TrackSelection Load(string path)
    {
        long stamp=File.Exists(path)?File.GetLastWriteTimeUtc(path).Ticks:0;
        return LocalFiles.Read<List<TrackSelection>>(file).FirstOrDefault(x=>x.Stamp==stamp &&
            x.Path.Equals(path,StringComparison.OrdinalIgnoreCase)) ?? new(path,stamp);
    }
    public void Save(TrackSelection selection)
    {
        if(selection.Stamp==0)return;
        var items=LocalFiles.Read<List<TrackSelection>>(file);
        items.RemoveAll(s=>s.Path.Equals(selection.Path,StringComparison.OrdinalIgnoreCase));
        items.Insert(0,selection);
        LocalFiles.Write(file,items.Take(500));
    }
}

public partial class PlayerWindow
{
    readonly List<string> extracted=[];
    void AddSub(string path)
    {
        if(!path.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)){engine?.AddSubtitle(path);return;}
        try
        {
            using var archive=ZipFile.OpenRead(path);
            var entries=archive.Entries.Where(e=>Path.GetExtension(e.Name).ToLowerInvariant() is ".ass" or ".ssa" or ".srt" or ".vtt" or ".smi" or ".lrc").ToArray();
            if(entries.Length==0){Note(L("لا توجد ترجمة نصية مدعومة","No supported text subtitles"));return;}
            if(entries.Length==1){ Extract(entries[0].FullName);return; }
            if(mini)Mini();
            pane="zip";Side.Visibility=Visibility.Visible;SideTitle.Text=L("اختيار ترجمة","Choose subtitle");
            SettingsTarget.Children.Clear();Scroll.ScrollToTop();
            foreach(var entry in entries.Take(500))
            {
                string key=entry.FullName;
                Row(key,()=>{Extract(key);Switch("tracks");});
            }
            void Extract(string key)
            {
                using var zip=ZipFile.OpenRead(path);
                var entry=zip.GetEntry(key)??throw new InvalidDataException();
                if(entry.Length>16*1024*1024)throw new InvalidDataException("Subtitle > 16 MiB");
                string target=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+Path.GetExtension(entry.Name));
                using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    extracted.Add(target);
                    using var input=entry.Open();
                    byte[] buffer=new byte[32768];
                    int n;
                    while((n=input.Read(buffer))>0)
                    {
                        if(output.Length+n>16*1024*1024)throw new InvalidDataException();
                        output.Write(buffer,0,n);
                    }
                }
                engine?.AddSubtitle(target);
            }
        }
        catch(Exception e) when(e is InvalidDataException or IOException or UnauthorizedAccessException){Error(e.Message);}
    }
    string lastAssMode="force";
    void SavePrefs()
    {
        if(check)return;
        try{LocalFiles.Write(Preferences,prefs);}
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){AppLog.Write(folder,ex.Message);}
    }
    void EnsureAssOverrideForStyle()
    {
        if(prefs.NormalizedAssOverride()!="no")return;
        prefs.AssOverride=lastAssMode;
        engine?.Set("sub-ass-override",lastAssMode);
    }
    readonly SubtitleSizeRequest subtitleSize=new();
    double CurrentSubtitleSize()=>subtitleSize.Current(state?.SubScale,prefs.SubtitleScale,Environment.TickCount64);
    void ApplySubtitleScale(double value,bool showFeedback=false)
    {
        value=PlayerPrefs.ClampSubtitleScale(value);
        prefs.SubtitleScale=value;
        if(engine!=null)subtitleSize.Request(value,Environment.TickCount64);
        engine?.Set("sub-scale",Mpv.F(value));
        RefreshSample();
        SavePrefs();
        if(showFeedback)Feedback(L("حجم الترجمة  ","Subtitle size  ")+Math.Round(value*100)+"%");
    }
    void ApplySubtitlePosition(double value)
    {
        value=PlayerPrefs.ClampSubtitlePosition(value);
        if(Math.Abs(value-100)>=0.5)EnsureAssOverrideForStyle();
        prefs.SubtitlePosition=value;
        engine?.Set("sub-pos",Mpv.F(value));
        SavePrefs();
    }
    void ApplyAssOverride(string mode)
    {
        mode=mode is "yes" or "force" or "strip"?mode:"no";
        if(mode!="no")lastAssMode=mode;
        prefs.AssOverride=mode;
        engine?.Set("sub-ass-override",mode=="no"?"scale":mode);
        if(mode!="no")
        {
            SetSubtitlePrefs(applyDefaults:true);
            engine?.Set("sub-scale",Mpv.F(prefs.SubtitleScale??1));
            engine?.Set("sub-pos",Mpv.F(prefs.SubtitlePosition??100));
        }
        SavePrefs();
    }
    void SetSubtitlePrefs(bool applyDefaults=false)
    {
        RefreshSample();
        string paths="sub;subs;Subs;Subtitles;subtitles";
        if(prefs.SubtitleFolder.Length>0)paths+=";"+prefs.SubtitleFolder;
        if(prefs.SubtitleFolder.Length>0)engine?.Set("sub-file-paths",paths);
        if(!prefs.ArabicFirst||prefs.Languages!="ara,ar,eng,en")engine?.Set("slang",prefs.SubtitleLanguage());
        string assMode=prefs.NormalizedAssOverride();
        if(assMode!="no")engine?.Set("sub-ass-override",assMode);
        else if(applyDefaults)engine?.Set("sub-ass-override","scale");
        if(applyDefaults||prefs.SubtitleBold)engine?.Set("sub-bold",prefs.SubtitleBold?"yes":"no");
        if(prefs.Background.Length>0)
        {
            engine?.Set("sub-border-style","background-box");
            engine?.Set("sub-back-color",prefs.Background);
        }
        else if(applyDefaults)
        {
            engine?.Set("sub-border-style","outline-and-shadow");
            engine?.Set("sub-back-color","#AF000000");
        }
        foreach(var (option,value,fallback) in new[]{
            ("sub-font",prefs.Font,"sans-serif"),
            ("sub-color",prefs.Color,"#FFFFFFFF"),
            ("sub-outline-size",prefs.Outline,"1.65")})
        {
            if(value.Length>0)engine?.Set(option,value);
            else if(applyDefaults)engine?.Set(option,fallback);
        }
    }
    Button Pill(object content,bool active,Action action,string? tooltip=null)
    {
        var btn=new Button{
            Content=content,
            Padding=new(4,7,4,7),
            Margin=new(2),
            HorizontalContentAlignment=HorizontalAlignment.Center,
            Background=active?Ui.Glass.Selected:Ui.Glass.Inset,
            Foreground=Brush(active?"#65DFB2":"#E4E9F1"),
            BorderBrush=active?Brush("#65DFB2"):Brush("#343942"),
            BorderThickness=new(1),
            FontSize=12,
            FontWeight=active?FontWeights.SemiBold:FontWeights.Normal,
            ToolTip=tooltip,
            Focusable=false
        };
        btn.Click+=(_,_)=>{try{action();}catch(Exception ex){Error(ex.Message);}};
        return btn;
    }
    void AssOverrideControl()
    {
        string mode=prefs.NormalizedAssOverride();
        if(mode!="no")lastAssMode=mode;
        bool active=mode!="no";
        Flag(L("تخصيص مظهر الترجمة","Custom subtitle style"),active,on=>{
            ApplyAssOverride(on?(lastAssMode=="strip"?"strip":"force"):"no");
            DrawPane();
        });
        if(active)
        {
            Flag(L("تجاهل تنسيق الملف بالكامل","Ignore file formatting"),mode=="strip",on=>{
                ApplyAssOverride(on?"strip":"force");
                DrawPane();
            });
            var tip=Label(L("فعّله إذا بقي لون أو حجم سطر ثابتًا.","Turn on if a line refuses to resize or recolor."));
            tip.Margin=new(2,0,2,6);
            tip.FontSize=12;
        }
        else
        {
            var note=Label(L("يعرض التنسيق الأصلي (وتكبير الحجم يعمل دائمًا).","Uses original style (resizing always works)."));
            note.Margin=new(2,0,2,6);
            note.FontSize=12;
        }
    }
    void SubtitleSizeControl(bool compact=false)
    {
        double current=PlayerPrefs.ClampSubtitleScale(CurrentSubtitleSize());
        var label=Label(L("حجم الترجمة","Subtitle size")+$"   {Math.Round(current*100)}%");
        if(compact)label.Margin=new(2,8,2,4);
        Slider slider=null!;
        bool updating=false;
        var quick=new UniformGrid{Columns=6,Margin=new(0,0,0,4)};
        var pills=new List<(double Value,Button Button)>();
        void RefreshPills(double value)
        {
            label.Text=L("حجم الترجمة","Subtitle size")+$"   {Math.Round(value*100)}%";
            foreach(var (preset,btn) in pills)
            {
                bool match=Math.Abs(value-preset)<0.01;
                btn.Background=match?Ui.Glass.Selected:Ui.Glass.Inset;
                btn.Foreground=Brush(match?"#65DFB2":"#E4E9F1");
                btn.BorderBrush=match?Brush("#65DFB2"):Brush("#343942");
                btn.FontWeight=match?FontWeights.SemiBold:FontWeights.Normal;
            }
        }
        void Pick(double value)
        {
            value=PlayerPrefs.ClampSubtitleScale(value);
            updating=true;
            slider.Value=value;
            updating=false;
            ApplySubtitleScale(value);
            RefreshPills(value);
        }
        quick.Children.Add(Pill("−",false,()=>Pick((prefs.SubtitleScale??current)-.1),L("تصغير 10%  Ctrl+−","Smaller 10%  Ctrl+−")));
        foreach(double preset in new[]{.75,1.0,1.25,1.5})
        {
            double p=preset;
            var btn=Pill($"{Math.Round(p*100)}%",Math.Abs(current-p)<0.01,()=>Pick(p),p==1.0?"Ctrl+0":null);
            pills.Add((p,btn));
            quick.Children.Add(btn);
        }
        quick.Children.Add(Pill("+",false,()=>Pick((prefs.SubtitleScale??current)+.1),L("تكبير 10%  Ctrl++","Larger 10%  Ctrl++")));
        SettingsTarget.Children.Add(quick);
        slider=new Slider{Style=(System.Windows.Style)FindResource("GlassSlider"),Minimum=.5,Maximum=3,Value=current,IsSnapToTickEnabled=true,TickFrequency=.05,
            FlowDirection=FlowDirection.LeftToRight,IsMoveToPointEnabled=true,Focusable=false};
        slider.ValueChanged+=(_,_)=>{
            if(updating)return;
            ApplySubtitleScale(slider.Value);
            RefreshPills(PlayerPrefs.ClampSubtitleScale(slider.Value));
        };
        SettingsTarget.Children.Add(slider);
    }
    void SubtitlePositionControl()
    {
        double current=PlayerPrefs.ClampSubtitlePosition(state?.SubPos??prefs.SubtitlePosition??100);
        var label=Label(L("موضع الترجمة","Subtitle position")+$"   {Math.Round(current)}");
        Slider slider=null!;
        bool updating=false;
        var quick=new UniformGrid{Columns=3,Margin=new(0,0,0,4)};
        void Pick(double value)
        {
            value=PlayerPrefs.ClampSubtitlePosition(value);
            updating=true;
            slider.Value=value;
            updating=false;
            label.Text=L("موضع الترجمة","Subtitle position")+$"   {Math.Round(value)}";
            ApplySubtitlePosition(value);
        }
        quick.Children.Add(Pill(L("↑  أعلى","↑  Up"),false,()=>Pick((prefs.SubtitlePosition??current)-5),L("رفع الترجمة","Move subtitle up")));
        quick.Children.Add(Pill("100",Math.Abs(current-100)<0.5,()=>Pick(100),L("الموضع الافتراضي","Default position")));
        quick.Children.Add(Pill(L("↓  أسفل","↓  Down"),false,()=>Pick((prefs.SubtitlePosition??current)+5),L("خفض الترجمة","Move subtitle down")));
        SettingsTarget.Children.Add(quick);
        slider=new Slider{Style=(System.Windows.Style)FindResource("GlassSlider"),Minimum=0,Maximum=150,Value=current,IsSnapToTickEnabled=true,TickFrequency=1,
            FlowDirection=FlowDirection.LeftToRight,IsMoveToPointEnabled=true,Focusable=false};
        slider.ValueChanged+=(_,_)=>{
            if(updating)return;
            double value=PlayerPrefs.ClampSubtitlePosition(slider.Value);
            label.Text=L("موضع الترجمة","Subtitle position")+$"   {Math.Round(value)}";
            ApplySubtitlePosition(value);
        };
        SettingsTarget.Children.Add(slider);
    }
    void SubtitlePane()
    {
        Row("‹  "+TitleFor("tracks"),()=>Switch("tracks"));
        AddSample(pin:true);
        AssOverrideControl();
        SubtitleSizeControl(compact:true);

        Label(L("الخط","Font"),true);
        string[] fontValues=["","IBM Plex Sans Arabic","Segoe UI","Arial","Tahoma","Cairo","Noto Sans Arabic","Inter"];
        string[] fontLabels=[L("افتراضي","Default"),..fontValues[1..],L("خط مخصص…","Custom…")];
        int fontIndex=Array.FindIndex(fontValues,f=>f.Equals(prefs.Font,StringComparison.OrdinalIgnoreCase));
        var customFont=new TextBox{Text=prefs.Font,FlowDirection=FlowDirection.LeftToRight,Margin=new(0,4,0,2),
            Visibility=fontIndex<0?Visibility.Visible:Visibility.Collapsed,ToolTip=L("اسم الخط المثبّت","Installed font name")};
        void ApplyFont(string value){EnsureAssOverrideForStyle();prefs.Font=value.Trim();SetSubtitlePrefs(true);SavePrefs();}
        customFont.LostKeyboardFocus+=(_,_)=>ApplyFont(customFont.Text);
        customFont.KeyDown+=(_,e)=>{if(e.Key==System.Windows.Input.Key.Enter)ApplyFont(customFont.Text);};
        var fontCombo=new ComboBox{ItemsSource=fontLabels,SelectedIndex=fontIndex<0?fontLabels.Length-1:fontIndex,
            HorizontalAlignment=HorizontalAlignment.Stretch,MinHeight=33,MaxDropDownHeight=300};
        fontCombo.SelectionChanged+=(_,_)=>{
            int i=fontCombo.SelectedIndex;
            if(i<0)return;
            bool isCustom=i==fontLabels.Length-1;
            customFont.Visibility=isCustom?Visibility.Visible:Visibility.Collapsed;
            if(!isCustom)ApplyFont(fontValues[i]);
        };
        SettingsTarget.Children.Add(fontCombo);
        SettingsTarget.Children.Add(customFont);

        Flag(L("خط عريض","Bold text"),prefs.SubtitleBold,v=>{EnsureAssOverrideForStyle();prefs.SubtitleBold=v;SetSubtitlePrefs(true);SavePrefs();});

        Label(L("لون النص","Text color"),true);
        var colorGrid=new UniformGrid{Columns=6,Margin=new(0,0,0,4)};
        string[] palette=["#FFFFFF","#FFE066","#7CE8FF","#65DFB2","#FFB3C6","#D8DDE6"];
        string activeColor=string.IsNullOrEmpty(prefs.Color)?"#FFFFFF":prefs.Color;
        foreach(string hex in palette)
        {
            string code=hex;
            bool selected=activeColor.Equals(code,StringComparison.OrdinalIgnoreCase)||activeColor.Equals("#FF"+code[1..],StringComparison.OrdinalIgnoreCase);
            var swatch=new Border{Width=18,Height=18,CornerRadius=new(9),Background=(SolidColorBrush)new BrushConverter().ConvertFromString(code)!,
                BorderBrush=Brush("#55FFFFFF"),BorderThickness=new(1),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            colorGrid.Children.Add(Pill(swatch,selected,()=>{EnsureAssOverrideForStyle();prefs.Color=code=="#FFFFFF"?"":code;SetSubtitlePrefs(true);SavePrefs();DrawPane();},code));
        }
        SettingsTarget.Children.Add(colorGrid);

        Label(L("خلفية الترجمة","Background"),true);
        var bgGrid=new UniformGrid{Columns=4,Margin=new(0,0,0,4)};
        foreach(var (code,text) in new[]{
            ("",L("بدون","None")),
            ("#66000000",L("خفيف","Light")),
            ("#B3000000",L("داكن","Dark")),
            ("#E6000000",L("معتم","Solid"))})
        {
            string picked=code;
            bgGrid.Children.Add(Pill(text,string.Equals(prefs.Background,picked,StringComparison.OrdinalIgnoreCase),()=>{
                if(picked.Length>0)EnsureAssOverrideForStyle();
                prefs.Background=picked;SetSubtitlePrefs(true);SavePrefs();DrawPane();
            }));
        }
        SettingsTarget.Children.Add(bgGrid);

        double borderWidth=double.TryParse(prefs.Outline,System.Globalization.CultureInfo.InvariantCulture,out double parsedOutline)?Math.Clamp(parsedOutline,0,6):1.65;
        Range(L("سُمك الحدود","Border width"),0,6,.5,borderWidth,v=>{
            EnsureAssOverrideForStyle();
            prefs.Outline=Mpv.F(v);SetSubtitlePrefs(true);SavePrefs();
        });

        Row(L("إعادة ضبط مظهر الترجمة","Reset subtitle style"),()=>{
            prefs.SubtitleScale=1;
            prefs.SubtitlePosition=100;
            prefs.AssOverride="no";
            prefs.SubtitleBold=false;
            prefs.Font=prefs.Color=prefs.Outline=prefs.Background="";
            subtitleSize.Request(1,Environment.TickCount64);
            engine?.Set("sub-scale","1");
            engine?.Set("sub-pos","100");
            engine?.Set("sub-border-style","outline-and-shadow");
            engine?.Set("sub-outline-size","1.65");
            engine?.Set("sub-back-color","#AF000000");
            engine?.Set("sub-ass-override","scale");
            SetSubtitlePrefs(applyDefaults:true);
            SavePrefs();
            DrawPane();
            Note(L("تمت إعادة ضبط مظهر الترجمة","Subtitle style reset"));
        });

        var langPanel=new StackPanel{Margin=new(0,4,0,0)};
        langPanel.Children.Add(new TextBlock{Text=L("اللغات بالترتيب","Language priority"),FontSize=13,Foreground=Brush("#9CADBD"),Margin=new(2,6,2,4)});
        var lang=new TextBox{Text=prefs.Languages,FlowDirection=FlowDirection.LeftToRight};
        langPanel.Children.Add(lang);
        Button PanelBtn(string text,Action run)
        {
            var b=new Button{Content=text,Background=Ui.Glass.Inset,Padding=new(12,9,12,9),Margin=new(0,6,0,0),HorizontalAlignment=HorizontalAlignment.Stretch};
            b.Click+=(_,_)=>{try{run();}catch(Exception ex){Error(ex.Message);}};
            langPanel.Children.Add(b);
            return b;
        }
        PanelBtn(L("اختيار مجلد إضافي","Choose subtitle folder"),()=>{
            var dialog=new OpenFolderDialog();
            if(dialog.ShowDialog()==true){prefs.SubtitleFolder=dialog.FolderName;SetSubtitlePrefs();SavePrefs();Note(dialog.FolderName);}
        });
        if(prefs.SubtitleFolder!="")PanelBtn(L("إلغاء المجلد الإضافي","Remove extra folder"),()=>{
            prefs.SubtitleFolder="";engine?.Set("sub-file-paths","sub;subs;Subs;Subtitles;subtitles");SavePrefs();DrawPane();
        });
        PanelBtn(L("حفظ أولوية اللغات","Save language priority"),()=>{
            prefs.Languages=lang.Text.Trim();
            SetSubtitlePrefs();
            SavePrefs();
            Note(L("تسري أولوية اللغات على الفيديو التالي","Language priority applies to the next video"));
        });
        SettingsTarget.Children.Add(new Expander{
            Header=L("اللغات والمجلد","Languages & folder"),
            Foreground=Brush("#D8E6ED"),
            Content=langPanel,
            IsExpanded=false,
            Margin=new(0,8,0,0)
        });
    }
}
