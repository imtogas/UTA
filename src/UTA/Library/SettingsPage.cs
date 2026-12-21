using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UTA.Ui;

namespace UTA.Library;

internal sealed partial class Hub
{
    int settingsGroup;
    (int,bool)? builtSettingsRail;
    void SettingsPage()
    {
        body.MaxWidth=820;body.HorizontalAlignment=HorizontalAlignment.Stretch;
        var sections=new[]{
            L("عام","General"),L("المظهر","Appearance"),L("مجلدات الوسائط","Media folders"),L("المعلومات والصور","Metadata & artwork"),
            L("التشغيل","Playback"),L("جودة الفيديو","Video quality"),L("الصوت والترجمة","Audio & subtitles"),
            L("التصوير","Capture settings"),L("الاختصارات","Hotkeys"),L("النسخ والاستعادة","Backup & restore"),L("متقدم","Advanced")
        };
        string[] icons=["gear-six","palette","folder","image","play","sparkle","speaker-high","video-camera","keyboard","export","gear-six"];
        if(builtSettingsRail!=(settingsGroup,arabic()))
        {
            settingsRail.Children.Clear();
            builtSettingsRail=(settingsGroup,arabic());
            for(int i=0;i<sections.Length;i++)
            {
                int group=i;
                bool active=i==settingsGroup;
                var line=new StackPanel{Orientation=Orientation.Horizontal};
                line.Children.Add(new PhIcon{Kind=icons[i],Size=16,Foreground=B(active?mint:muted),VerticalAlignment=VerticalAlignment.Center});
                line.Children.Add(T(sections[i],13,active?mint:"#E5EAF1",active));
                var link=Btn(line,()=>{if(settingsGroup==group){scroll.ScrollToTop();return;}Owner.Remember();settingsGroup=group;scroll.ScrollToTop();Render();});
                link.Margin=new(3,2,3,2);
                link.Background=active?B("#183A32"):Brushes.Transparent;
                link.HorizontalAlignment=HorizontalAlignment.Stretch;
                link.HorizontalContentAlignment=HorizontalAlignment.Left;
                link.Padding=new(9,3,6,3);
                settingsRail.Children.Add(link);
            }
        }
        Say(sections[settingsGroup],28,"#F2F3F5");
        string[] notes=[
            L("تحكّم بما يحدث عند تسجيل الدخول وإغلاق النافذة.","Choose how UTA opens and runs in the background."),
            L("اختر اللغة وحجم البطاقات وشكل القائمة.","Choose the language, navigation and poster size."),"",
            L("تحكّم بالمصادر المتصلة والبوسترات المحفوظة.","Manage online providers and cached artwork."),
            L("اختر كيف تستأنف المشاهدة وتنتقل بين الحلقات.","Control resume, speed and episode transitions."),
            L("اختر ملف المشاهدة ثم اضبط جودة الصورة.","Choose a viewing profile and adjust image quality."),
            L("اضبط اللغات المفضلة والتوقيت.","Set preferred languages, size and timing."),
            L("تعمل أدوات التصوير في نافذة مستقلة.","Capture runs in its own window."),
            L("اختصارات التصوير والمشغّل مستقلة.","Manage capture and playback shortcuts separately."),
            L("احفظ نسخة محلية من الإعدادات والفهرس.","Keep a local copy of your settings and catalog."),
            L("خيارات MPV المتقدمة. اترك القيم الافتراضية عند الشك.","Advanced MPV controls. Keep defaults if unsure.")];
        if(notes[settingsGroup]!="")Say(notes[settingsGroup]);
        body.Children.Add(new Border{Height=1,Background=B("#303238"),Margin=new(8,12,8,12)});
        switch(settingsGroup)
        {
            case 0:
                var o=db.Options;
                Say(L("التشغيل والخلفية","Startup & background"),16,"#F2F3F5");
                Toggle(L("تشغيل UTA مع Windows","Start UTA with Windows"),!Owner.Testing&&Player.PlayerWindow.StartupEnabled,b=>{if(!Owner.Testing)Player.PlayerWindow.StartWithWindows(b);});
                Toggle(L("البدء في شريط النظام","Start minimized to System Tray"),Owner.StartInTray,b=>Owner.StartInTray=b);
                Toggle(L("بدء محرك التصوير تلقائيًا","Automatically start capture engine"),Owner.AutoStartCapture,b=>Owner.AutoStartCapture=b);
                Toggle(L("تفعيل الإعادة الفورية تلقائيًا","Automatically enable Instant Replay"),Owner.AutoEnableReplay,b=>Owner.AutoEnableReplay=b);
                Say(L("يتبع الحفظ الذكي إعداد التصوير المحفوظ. تفعيل الإعادة عند البدء لا يبدأ تسجيلًا مستمرًا، وتعطيله يبقي إعداد الإعادة الحالي.","Smart Save follows your saved capture settings. Replay starts with the engine without continuous recording. Leave it off to keep your existing replay setting."));
                Toggle(L("التصغير إلى شريط النظام","Minimize to tray"),Owner.MinimizeToTray,b=>Owner.MinimizeToTray=b);
                Toggle(L("الإغلاق إلى شريط النظام","Close to tray"),Owner.CloseToTray,b=>Owner.CloseToTray=b);
                string[] startPages=["home","library","player"];
                var landing=new ComboBox{ItemsSource=new[]{Label("home"),Label("library"),L("المشغّل","Player")},
                    SelectedIndex=Math.Max(0,Array.IndexOf(startPages,Owner.StartupPage)),Width=160,Margin=new(6)};
                landing.SelectionChanged+=(_,_)=>{if(landing.SelectedIndex>=0)Owner.StartupPage=startPages[landing.SelectedIndex];};
                Row(T(L("صفحة البدء","Startup page")),landing);
                Say(L("سلوك المكتبة","Library behavior"),16,"#F2F3F5");
                Toggle(L("تعليق الفهرسة أثناء اللعب","Pause library scanning while gaming"),o.PauseWhileGaming,b=>{o.PauseWhileGaming=b;db.Put("main",o);});
                Toggle(L("إخفاء تفاصيل الحلقات التي لم أشاهدها","Hide spoilers"),o.HideSpoilers,b=>{o.HideSpoilers=b;db.Put("main",o);});
                Toggle(L("إخفاء صور الحلقات غير المشاهدة","Hide unwatched episode images"),o.HideEpisodeImages,b=>{o.HideEpisodeImages=b;db.Put("main",o);});
                var points=new ComboBox{ItemsSource=new[]{50,70,80,90,95,100},Text=o.Threshold.ToString(),IsEditable=true,Width=80,Margin=new(6)};
                points.LostKeyboardFocus+=(_,_)=>{if(int.TryParse(points.Text,out int i)&&i>=50&&i<=100){o.Threshold=i;db.Put("main",o);}};
                Row(T(L("نسبة اكتمال المشاهدة","Watched threshold")+" %"),points);
                if(Owner.CanUpdate||!AppInfo.IsRelease)UpdateSettings();
                break;
            case 1:
                Say(L("ثيم البرنامج","App theme"),18,"#FFFFFF");
                Toggle("New Genesis",Genesis.Enabled,SetGenesis);
                Say(L("الأخضر هو الافتراضي. يتغيّر مظهر التصوير عند العودة إلى نافذته.","Classic green is the default. Capture follows when you return to its window."));
                Row(Btn(L("English","العربية"),()=>{Owner.Section("lang");Open();}),Btn(L("طي القائمة الجانبية أو توسيعها","Toggle sidebar"),()=>{collapsed=!collapsed;Render();}));
                var sizes=new ComboBox{ItemsSource=new[]{115,150,180},SelectedItem=Owner.PosterWidth,MinWidth=110,Margin=new(6)};
                sizes.SelectionChanged+=(_,_)=>{if(sizes.SelectedItem is int size)Owner.PosterWidth=size;};
                Row(T(L("عرض البوستر","Poster width")),sizes);
                HomeOrderControls();
                break;
            case 2: Sources();break;
            case 3: MetadataControls();break;
            case 4: Media("basic-playback");break;
            case 5: Media("basic-video");break;
            case 6:
                Media("basic-audio");
                Row(Btn(L("مزج صوت التصوير","Capture audio mixer"),()=>Access("audio")));
                break;
            case 7:
                Say(L("خيارات بدء التصوير مع Windows في قسم عام.","Automatic capture and login options are under General."));
                Row(Btn(L("بدء محرك التصوير","Start capture engine"),()=>
                {
                    try { Owner.LaunchCapture(background:false); }
                    catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException) { status.Text=ex.Message; }
                }));
                Say(L("إعدادات الالتقاط والجودة والإعادة والحفظ الذكي موجودة في نافذة التصوير.","Capture, quality, replay and Smart Save controls are in Capture & Studio."));
                Row(Btn(L("فتح التصوير","Open Capture"),()=>Access("capture"),true));
                break;
            case 8:
                Row(Btn(L("اختصارات التصوير","Capture hotkeys"),()=>Access("hotkeys"),true));
                Say(L("Ctrl+J   ·   تبديل جودة Anime4K أثناء المشاهدة","Ctrl+J   ·   Cycle Anime4K quality during playback"));
                Say(L("يمكن تحرير اختصارات MPV في ملف input.conf من الإعدادات المتقدمة.","Edit MPV shortcuts through input.conf under Advanced."));
                break;
            case 9: BackupSettings();break;
            case 10:
                Media("advanced");
                break;
        }
        void Media(string part)
        {
            var controls=new StackPanel{HorizontalAlignment=HorizontalAlignment.Stretch,Margin=new(7,4,7,16)};
            body.Children.Add(controls);
            Owner.EmbedSettings(controls,part);
        }
    }
    void Toggle(string name,bool value,Action<bool> apply)
    {
        var toggle=new CheckBox{Content=new TextBlock{Text=name,TextWrapping=TextWrapping.Wrap,MaxWidth=Math.Max(140,Math.Min(570,Owner.ActualWidth-570)),FontSize=15},IsChecked=value,Style=(Style)Owner.FindResource("PreferenceSwitch")};
        toggle.Click+=(_,_)=>{
            try{apply(toggle.IsChecked==true);}
            catch(Exception ex){toggle.IsChecked=value;Player.WorkspaceDialog.Show(Owner,ex.Message,arabic(),false);}
        };
        var row=new Border{Child=toggle,Background=B("#1C1F24"),Padding=new(6,1,6,1),CornerRadius=new(8),Margin=new(6,2,6,2)};
        body.Children.Add(row);
    }
}
