using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UTA.Ui;

namespace UTA.Player;

public partial class PlayerWindow
{
    internal void PlaybackSettings(string part)=>Section("player-settings "+part);

    void ApplyPlayback()
    {
        if(engine==null)return;
        SetSubtitlePrefs();
        engine.Set("volume",Mpv.F(prefs.Volume));
        engine.Set("mute",prefs.Mute?"yes":"no");
        engine.Set("hwdec",prefs.Hardware);
        SetAutoNext(prefs.Next);
        engine.Set("keep-open-pause","yes");
        engine.Resume(prefs.Resume);
        if(prefs.AudioLanguage!="")engine.Set("alang",prefs.AudioLanguage);
        if(prefs.AudioOutput!="")engine.Set("audio-device",prefs.AudioOutput);
        if(prefs.AudioDelay!=0)engine.Set("audio-delay",Mpv.F(prefs.AudioDelay));
        if(prefs.SubtitleDelay!=0)engine.Set("sub-delay",Mpv.F(prefs.SubtitleDelay));
        if(prefs.SubtitleScale is double scale)engine.Set("sub-scale",Mpv.F(scale));
        if(prefs.SubtitlePosition is double height)engine.Set("sub-pos",Mpv.F(height));
        if(prefs.PlaybackSpeed!=1)engine.Set("speed",Mpv.F(prefs.PlaybackSpeed));
    }

    string PresetDescription(string preset)=>preset switch{
        "Anime4K Performance"=>L("تكبير خفيف للأنمي. أقل حمل بين أوضاع Anime4K.","Light anime upscaling with the lowest Anime4K GPU cost."),
        "Anime4K Balanced"=>L("توازن بين وضوح خطوط الأنمي واستخدام البطاقة.","Sharper anime lines with moderate GPU use."),
        "Anime4K High"=>L("استعادة تفاصيل أقوى. يحتاج بطاقة أسرع.","Stronger restoration. Uses more GPU time."),
        "Anime4K Ultra"=>L("أعلى جودة Anime4K وأعلى حمل. راقب الإطارات الساقطة عند 4K.","Highest Anime4K quality and GPU cost. Watch for dropped frames at 4K."),
        "Cinema"=>L("تحجيم وتدرجات مناسبة للأفلام.","Film-friendly scaling and smoother gradients."),
        "Custom"=>L("اختر GLSL وFSRCNNX من إعدادات الصورة المتقدمة.","Choose GLSL and FSRCNNX in advanced picture settings."),
        _=>L("صورة المصدر مع التحجيم العادي. خيار مناسب للأجهزة الأضعف.","Source picture with standard scaling. Suitable for lower-powered hardware.")
    };

    void BasicPane()
    {
        if(embeddedSettings==null)
        {
            var nav=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Margin=new(0,0,0,4)};
            nav.Children.Add(Pill(L("الصورة","Picture"),pane is "basic" or "basic-video",()=>Switch("basic-video")));
            nav.Children.Add(Pill(L("الصوت والترجمة","Audio & subtitles"),pane=="basic-audio",()=>Switch("basic-audio")));
            nav.Children.Add(Pill(L("التشغيل","Playback"),pane=="basic-playback",()=>Switch("basic-playback")));
            nav.Children.Add(Pill(L("متقدم","Advanced"),pane=="advanced",()=>Switch("advanced")));
            SettingsTarget.Children.Add(nav);
        }
        if(pane is "basic" or "basic-video")
        {
            Label(L("جودة الصورة","Picture quality"),true);
            PictureSelection();
            string mode=prefs.Hardware=="auto-safe"?L("تلقائي (موصى به)","Automatic (recommended)"):prefs.Hardware;
            Choice(L("تسريع الأجهزة","Hardware acceleration"),[L("تلقائي (موصى به)","Automatic (recommended)"),L("متقدم","Advanced")+(prefs.Hardware=="auto-safe"?"":" · "+mode)],
                prefs.Hardware=="auto-safe"?0:1,i=>{
                    if(i==0){prefs.Hardware="auto-safe";engine?.Set("hwdec",prefs.Hardware);}
                    else Switch("advanced");
                },icon:"gear-six");
            Label(L("يختار MPV مفكك ترميز مناسبًا عند توفره.","MPV selects a compatible decoder when available."));
            var picture=ActivePicture;
            Choice("HDR",[L("تلقائي","Automatic"),L("خرج SDR","SDR output"),L("إعدادات HDR المتقدمة","Advanced HDR settings")],picture.Sdr?1:0,i=>{
                if(i==2){Switch("image");return;} picture.Sdr=i==1;PictureChanged();
            },icon:"monitor");
            Label(L("اختر SDR إذا ظهرت ألوان HDR غير مناسبة على شاشتك.","Choose SDR output if HDR looks incorrect on your display."));
            Row(L("التحكم المتقدم بالصورة والفلاتر","Advanced picture & filters"),()=>Switch("image"));
        }
        if(pane=="basic-audio")
        {
            Label(L("الصوت","Audio"),true);
            Languages("speaker-high",L("لغة الصوت المفضّلة","Preferred audio language"),prefs.AudioLanguage,
                val=>{prefs.AudioLanguage=val;engine?.Set("alang",val);});
            Range(L("مستوى الصوت","Volume"),0,100,1,prefs.Volume,val=>{
                prefs.Volume=val;engine?.Set("volume",Mpv.F(val));
            });
            Label(L("الترجمات","Subtitles"),true);
            Languages("closed-captioning",L("لغة الترجمة المفضّلة","Preferred subtitle language"),prefs.Languages,val=>{
                prefs.Languages=val;engine?.Set("slang",prefs.SubtitleLanguage());
            });
            Flag(L("العربية أولًا","Arabic first"),prefs.ArabicFirst,val=>{prefs.ArabicFirst=val;engine?.Set("slang",prefs.SubtitleLanguage());});
            AddSample();
            SubtitleSizeControl(compact:true);
            Pair(L("مظهر الترجمة","Subtitle style"),()=>Switch("subtitles"),L("تفاصيل الترجمات والمسارات","Subtitle & track details"),()=>Switch("tracks"));
            bool hasTimingEdit=Math.Abs(state?.AudioDelay??prefs.AudioDelay)>0.01||Math.Abs(state?.SubDelay??prefs.SubtitleDelay)>0.01;
            PanelGroup(L("التوقيت والمظهر المتقدم","Timing & advanced styling"),hasTimingEdit,()=>{
                Range(L("تأخير الصوت (ث)","Audio delay (s)"),-5,5,.05,state?.AudioDelay??prefs.AudioDelay,val=>{
                    if(state?.Path is {Length:>0})engine?.TrackOption("audio-delay",Mpv.F(val));
                    else prefs.AudioDelay=val;
                });
                Range(L("تأخير الترجمة (ث)","Subtitle delay (s)"),-30,30,.1,state?.SubDelay??prefs.SubtitleDelay,val=>{
                    if(state?.Path is {Length:>0})engine?.TrackOption("sub-delay",Mpv.F(val));
                    else prefs.SubtitleDelay=val;
                });
                SubtitlePositionControl();
                AssOverrideControl();
            });
        }
        if(pane=="basic-playback")
        {
            Label(L("التشغيل","Playback"),true);
            Flag(L("استئناف المشاهدة تلقائيًا","Resume playback"),prefs.Resume,val=>{prefs.Resume=val;engine?.Resume(val);});
            Flag(L("تشغيل الحلقة التالية تلقائيًا","Auto play next episode"),prefs.Next,SetAutoNext);
            Flag(L("تخطّي المقدمة تلقائيًا","Auto-skip intro"),prefs.AutoSkipIntro,val=>{prefs.AutoSkipIntro=val;SavePrefs();});
            Flag(L("معاينة المشهد عند تمرير المؤشر","Preview scenes on hover"),prefs.SeekPreview,val=>{prefs.SeekPreview=val;if(!val)ClearPreview();});
            SpeedControl();
        }
        var resetContent=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        resetContent.Children.Add(new PhIcon{Kind="arrow-counter-clockwise",Size=16,Foreground=Brush("#D8E6ED"),VerticalAlignment=VerticalAlignment.Center});
        resetContent.Children.Add(new TextBlock{Text=L("إعادة الإعدادات الافتراضية للمشغل","Reset player defaults"),Margin=new(8,0,0,0),VerticalAlignment=VerticalAlignment.Center});
        var resetBtn=new Button{
            Content=resetContent,
            Background=Brushes.Transparent,
            BorderBrush=Brush("#46515F"),
            BorderThickness=new(1),
            Foreground=Brush("#D8E6ED"),
            Padding=new(12,9,12,9),
            Margin=new(0,12,0,2),
            HorizontalAlignment=HorizontalAlignment.Stretch,
            HorizontalContentAlignment=HorizontalAlignment.Center
        };
        resetBtn.Click+=(_,_)=>{try{ResetPlayback();}catch(Exception ex){Error(ex.Message);}};
        SettingsTarget.Children.Add(resetBtn);
    }

    void Languages(string icon,string title,string current,Action<string> apply)
    {
        string[] labels=[L("تلقائي","Automatic"),L("العربية","Arabic"),L("الإنجليزية","English"),L("اليابانية","Japanese"),L("الفرنسية","French"),L("لغة أخرى","Other languages")];
        string[] values=["","ara,ar","eng,en","jpn,ja","fra,fr"];
        int selected=Array.IndexOf(values,current);
        var custom=new TextBox{Text=current,FlowDirection=FlowDirection.LeftToRight,Margin=new(0,4,0,4)};
        custom.ToolTip="ara,ar,jpn,ja,eng,en";
        custom.Visibility=selected<0?Visibility.Visible:Visibility.Collapsed;
        custom.LostKeyboardFocus+=(_,_)=>apply(custom.Text.Trim());
        Choice(title,labels,selected<0?5:selected,i=>{
            custom.Visibility=i==5?Visibility.Visible:Visibility.Collapsed;
            if(i<5)apply(values[i]);
        },icon:icon);
        SettingsTarget.Children.Add(custom);
    }

    void ResetPlayback()
    {
        if(!WorkspaceDialog.Show(this,L("إعادة إعدادات المشغّل الافتراضية؟ ستبقى ملفات MPV وسجل المشاهدة.","Reset player preferences? MPV files and viewing history are kept."),prefs.Arabic))return;
        var arabic=prefs.Arabic;
        prefs=new PlayerPrefs{Arabic=arabic,CheckForUpdates=prefs.CheckForUpdates,StartupPage=prefs.StartupPage,StartMinimized=prefs.StartMinimized,
            StartInTray=prefs.StartInTray,AutoStartCapture=prefs.AutoStartCapture,AutoEnableReplay=prefs.AutoEnableReplay,
            MinimizeToTray=prefs.MinimizeToTray,CloseToTray=prefs.CloseToTray,SidebarCollapsed=prefs.SidebarCollapsed,PosterWidth=prefs.PosterWidth};
        engine?.Set("alang","");
        engine?.Set("audio-device","auto");
        engine?.Set("slang",prefs.SubtitleLanguage());
        engine?.Set("speed","1");
        subtitleSize.Request(1,Environment.TickCount64);
        engine?.Set("sub-scale","1");
        engine?.Set("sub-pos","100");
        engine?.Set("sub-ass-override","scale");
        engine?.Set("sub-bold","no");
        engine?.Set("sub-font","sans-serif");
        engine?.Set("sub-color","#FFFFFFFF");
        engine?.Set("sub-border-style","outline-and-shadow");
        engine?.Set("sub-outline-size","1.65");
        engine?.Set("sub-back-color","#AF000000");
        ApplyPlayback();ApplyPicture();DrawPane();
    }
}
