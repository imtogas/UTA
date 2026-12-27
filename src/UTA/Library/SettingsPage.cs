using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UTA.Ui;

namespace UTA.Library;

internal sealed partial class Hub
{
    int settingsGroup;
    int playerSettingsTab;
    (int,bool)? builtSettingsRail;
    internal int SettingsSectionCount=>settingsRail.Children.Count;
    void SettingsPage()
    {
        body.MaxWidth=820;body.HorizontalAlignment=HorizontalAlignment.Stretch;
        var sections=new[]{
            L("عام","General"),L("المظهر","Appearance"),L("مجلدات الوسائط","Media folders"),L("المعلومات والصور","Metadata & artwork"),
            L("المشغّل","Player"),L("التصوير والاختصارات","Capture & hotkeys"),L("النسخ والمتقدم","Backup & advanced")
        };
        string[] icons=["gear-six","palette","folder","image","monitor-play","video-camera","export"];
        settingsGroup=Math.Clamp(settingsGroup,0,sections.Length-1);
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
            L("إعدادات التشغيل وجودة الصورة والصوت والترجمة.","Control playback, picture quality, audio and subtitles."),
            L("أدوات التصوير واختصارات لوحة المفاتيح.","Capture controls and keyboard shortcuts."),
            L("النسخ الاحتياطي وإعدادات MPV المتقدمة.","Backups and advanced MPV options.")];
        if(notes[settingsGroup]!="")Say(notes[settingsGroup]);
        body.Children.Add(new Border{Height=1,Background=B("#303238"),Margin=new(8,12,8,12)});
        switch(settingsGroup)
        {
            case 0:
                var o=db.Options;
                Say(L("التشغيل والخلفية","Startup & background"),16,"#F2F3F5");
                bool startupOn=false;
                if(!Owner.Testing)
                {
                    try{startupOn=Player.PlayerWindow.StartupEnabled;}
                    catch(Exception ex) when(ex is System.Security.SecurityException or UnauthorizedAccessException){}
                }
                Toggle(L("تشغيل UTA مع Windows","Start UTA with Windows"),startupOn,b=>{if(!Owner.Testing)Player.PlayerWindow.StartWithWindows(b);});
                string[] startPages=["home","library","player"];
                var landing=new ComboBox{ItemsSource=new[]{Label("home"),Label("library"),L("المشغّل","Player")},
                    SelectedIndex=Math.Max(0,Array.IndexOf(startPages,Owner.StartupPage)),Width=160,Margin=new(6)};
                landing.SelectionChanged+=(_,_)=>{if(landing.SelectedIndex>=0)Owner.StartupPage=startPages[landing.SelectedIndex];};
                Row(T(L("صفحة البدء","Startup page")),landing);
                SettingsGroup(L("شريط النظام والخلفية","System tray & background"),Owner.StartInTray||Owner.MinimizeToTray||Owner.CloseToTray,p=>{
                    Toggle(L("البدء في شريط النظام","Start minimized to System Tray"),Owner.StartInTray,b=>Owner.StartInTray=b,p);
                    Toggle(L("التصغير إلى شريط النظام","Minimize to tray"),Owner.MinimizeToTray,b=>Owner.MinimizeToTray=b,p);
                    Toggle(L("الإغلاق إلى شريط النظام","Close to tray"),Owner.CloseToTray,b=>Owner.CloseToTray=b,p);
                });
                SettingsGroup(L("التشغيل التلقائي للتصوير","Capture auto-start"),Owner.AutoStartCapture||Owner.AutoEnableReplay,p=>{
                    Toggle(L("بدء محرك التصوير تلقائيًا","Automatically start capture engine"),Owner.AutoStartCapture,b=>Owner.AutoStartCapture=b,p);
                    Toggle(L("تفعيل الإعادة الفورية تلقائيًا","Automatically enable Instant Replay"),Owner.AutoEnableReplay,b=>Owner.AutoEnableReplay=b,p);
                    p.Children.Add(T(L("يتبع الحفظ الذكي إعداد التصوير المحفوظ. تفعيل الإعادة عند البدء لا يبدأ تسجيلًا مستمرًا، وتعطيله يبقي إعداد الإعادة الحالي.","Smart Save follows your saved capture settings. Replay starts with the engine without continuous recording. Leave it off to keep your existing replay setting."),13,muted));
                });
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
                Say(L("اللغة والتخطيط","Language & layout"),18,"#FFFFFF");
                Row(IconAction("arrows-counter-clockwise",L("English","العربية"),()=>{Owner.Section("lang");Open();}),
                    IconAction("rows",L("طي القائمة الجانبية أو توسيعها","Toggle sidebar"),()=>{collapsed=!collapsed;Render();}));
                var sizes=new ComboBox{ItemsSource=new[]{115,150,180},SelectedItem=Owner.PosterWidth,MinWidth=110,Margin=new(6)};
                sizes.SelectionChanged+=(_,_)=>{if(sizes.SelectedItem is int size)Owner.PosterWidth=size;};
                Row(T(L("عرض البوستر","Poster width")),sizes);
                HomeOrderControls();
                break;
            case 2: Sources();break;
            case 3: MetadataControls();break;
            case 4:
                var tabs=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new(6,0,6,10)};
                (string Icon,string Label)[] subTabs=[
                    ("play",L("التشغيل","Playback")),
                    ("sparkle",L("جودة الفيديو","Video quality")),
                    ("speaker-high",L("الصوت والترجمة","Audio & subtitles"))
                ];
                playerSettingsTab=Math.Clamp(playerSettingsTab,0,subTabs.Length-1);
                for(int t=0;t<subTabs.Length;t++)
                {
                    int tabIndex=t;
                    bool on=t==playerSettingsTab;
                    var content=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
                    content.Children.Add(new PhIcon{Kind=subTabs[t].Icon,Size=16,Foreground=B(on?mint:muted),VerticalAlignment=VerticalAlignment.Center});
                    content.Children.Add(new TextBlock{Text=subTabs[t].Label,Margin=new(7,0,0,0),FontSize=13,FontWeight=on?FontWeights.SemiBold:FontWeights.Normal,Foreground=B(on?mint:"#E5EAF1"),VerticalAlignment=VerticalAlignment.Center});
                    var tabBtn=Btn(content,()=>{if(playerSettingsTab==tabIndex)return;playerSettingsTab=tabIndex;Render();});
                    tabBtn.Background=B(on?"#183A32":"#22252B");
                    tabBtn.BorderBrush=B(on?mint:"#343942");
                    tabBtn.BorderThickness=new(1);
                    tabBtn.Margin=new(3,2,3,2);
                    tabBtn.Padding=new(10,8,10,8);
                    tabBtn.HorizontalAlignment=HorizontalAlignment.Stretch;
                    tabBtn.HorizontalContentAlignment=HorizontalAlignment.Center;
                    tabs.Children.Add(tabBtn);
                }
                body.Children.Add(tabs);
                if(playerSettingsTab==0)Media("basic-playback");
                else if(playerSettingsTab==1)Media("basic-video");
                else
                {
                    Media("basic-audio");
                    Row(Btn(L("مزج صوت التصوير","Capture audio mixer"),()=>Access("audio")));
                }
                break;
            case 5:
                Say(L("خيارات بدء التصوير مع Windows في قسم عام. إعدادات الالتقاط والجودة والإعادة في نافذة التصوير.","Automatic capture options are under General. Capture, quality and replay controls are in Capture & Studio."));
                Row(IconAction("video-camera",L("فتح التصوير","Open Capture"),()=>Access("capture"),true),
                    IconAction("play",L("بدء محرك التصوير","Start capture engine"),()=>
                    {
                        try { Owner.LaunchCapture(background:false); }
                        catch(Exception ex) when(ex is System.ComponentModel.Win32Exception or InvalidOperationException) { status.Text=ex.Message; }
                    }),
                    IconAction("keyboard",L("اختصارات التصوير","Capture hotkeys"),()=>Access("hotkeys")));
                var keysPanel=new StackPanel();
                keysPanel.Children.Add(T(L("اختصارات المشغّل والمكتبة","Player & Library shortcuts"),16,"#F2F3F5",true));
                (string Key,string Desc)[] shortcuts=[
                    ("Space",L("تشغيل / إيقاف مؤقت (أو اضغط مطوّلًا للتسريع 2×)","Play / pause (or hold for 2× speed)")),
                    ("←  /  →",L("رجوع أو تقديم 5 ثوانٍ","Seek ±5 seconds")),
                    ("F  /  Esc",L("ملء الشاشة / خروج","Fullscreen / exit")),
                    ("S",L("التقاط صورة ونسخها للحافظة","Screenshot & copy to clipboard")),
                    ("Ctrl + / − / 0",L("تكبير أو تصغير أو إعادة حجم الترجمة","Resize or reset subtitles")),
                    ("Ctrl + J",L("تبديل جودة Anime4K أثناء المشاهدة","Cycle Anime4K quality during playback")),
                    ("Ctrl + F",L("البحث داخل المكتبة","Search inside Library"))
                ];
                foreach(var (key,desc) in shortcuts)
                {
                    var line=new DockPanel{Margin=new(0,6,0,2)};
                    var badge=new Border{
                        Background=B("#23262C"),
                        BorderBrush=B("#393D44"),
                        BorderThickness=new(1),
                        CornerRadius=new(6),
                        MinWidth=118,
                        Padding=new(9,4,9,4),
                        Margin=new(0,0,12,0),
                        FlowDirection=FlowDirection.LeftToRight,
                        VerticalAlignment=VerticalAlignment.Center,
                        Child=new TextBlock{Text=key,FontSize=13,FontWeight=FontWeights.SemiBold,Foreground=B(mint),FlowDirection=FlowDirection.LeftToRight,HorizontalAlignment=HorizontalAlignment.Center}
                    };
                    DockPanel.SetDock(badge,Dock.Left);
                    line.Children.Add(badge);
                    line.Children.Add(T(desc,14,"#E5EAF1"));
                    keysPanel.Children.Add(line);
                }
                var shortcutsCard=Tile(keysPanel,"#1B1D22");
                shortcutsCard.Padding=new(14,12,14,12);
                body.Children.Add(shortcutsCard);
                Say(L("يمكن تحرير اختصارات MPV في ملف input.conf من قسم النسخ والمتقدم.","Edit MPV shortcuts through input.conf under Backup & advanced."));
                break;
            case 6:
                BackupSettings();
                body.Children.Add(new Border{Height=1,Background=B("#303238"),Margin=new(8,16,8,12)});
                Say(L("خيارات المشغّل المتقدمة","Advanced player options"),18,"#F2F3F5");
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
    Expander SettingsGroup(string header,bool expanded,Action<StackPanel> build)
    {
        var panel=new StackPanel{Margin=new(0,4,0,4)};
        build(panel);
        var expander=new Expander{
            Header=header,
            Foreground=B("#E5EAF1"),
            Content=panel,
            IsExpanded=expanded,
            Margin=new(6,8,6,4)
        };
        body.Children.Add(expander);
        return expander;
    }
    void Toggle(string name,bool value,Action<bool> apply,Panel? target=null)
    {
        var toggle=new CheckBox{Content=new TextBlock{Text=name,TextWrapping=TextWrapping.Wrap,MaxWidth=Math.Max(140,Math.Min(570,Owner.ActualWidth-570)),FontSize=15},IsChecked=value,Style=(Style)Owner.FindResource("PreferenceSwitch")};
        toggle.Click+=(_,_)=>{
            try{apply(toggle.IsChecked==true);}
            catch(Exception ex){toggle.IsChecked=value;Player.WorkspaceDialog.Show(Owner,ex.Message,arabic(),false);}
        };
        var row=new Border{Child=toggle,Background=B("#1C1F24"),Padding=new(6,1,6,1),CornerRadius=new(8),Margin=new(6,2,6,2)};
        (target??body).Children.Add(row);
    }
}
