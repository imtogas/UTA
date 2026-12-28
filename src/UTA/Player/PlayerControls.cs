using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UTA.Ui;

namespace UTA.Player;

public partial class PlayerWindow
{
    static SolidColorBrush Brush(string value)=>Ui.Genesis.Brush(value);
    TextBlock? info;
    void SetMiniControls()
    {
        volume.Visibility=mini?Visibility.Collapsed:Visibility.Visible;
        InlineElapsed.Visibility=InlineTotal.Visibility=floating?Visibility.Collapsed:Visibility.Visible;
        TimePair.Visibility=floating?Visibility.Visible:Visibility.Collapsed;
        foreach(var control in new UIElement[]{speed,shot,quickButton})
            control.Visibility=mini||floating?Visibility.Collapsed:Visibility.Visible;
        miniToggle.Visibility=floating?Visibility.Collapsed:Visibility.Visible;
        previousEpisode.Padding=nextEpisode.Padding=mini?new(4,6,4,6):new(10,6,10,6);
        Transport.Margin=mini?new(10,0,10,5):new(17,6,17,10);
        playButton.Padding=mini?new(6):new(11);
        playButton.Margin=mini?new(3,0,3,0):new(9,0,9,0);
        miniToggle.ToolTip=mini?L("استعادة النافذة   Esc","Restore window   Esc"):L("المشغّل المصغر","Mini player");
        System.Windows.Automation.AutomationProperties.SetName(miniToggle,miniToggle.ToolTip.ToString()!);
        miniToggle.Foreground=Brush(mini?"#65E7B9":"#E4E9F1");
    }
    Button shot=null!,previousEpisode=null!,nextEpisode=null!,playButton=null!,miniToggle=null!;
    readonly Dictionary<string,Button> panelButtons=[];
    void HighlightActivePane()
    {
        string active=pane switch{
            "share-quick"=>"more",
            _ when pane.StartsWith("share-")=>pane[6..],
            "tracks" or "sync" or "subtitles"=>"tracks",
            "basic" or "basic-video" or "basic-audio" or "basic-playback" or "advanced" or "output"=>"basic",
            "list"=>"list",
            "image"=>"image",
            "info"=>"info",
            _=>""
        };
        if(active is "list" or "info" or "basic"||pane=="view")active="more";
        foreach(var (key,btn) in panelButtons)
        {
            bool on=headerMenu!=null?headerMenu.PlacementTarget==btn:key==active;
            btn.Background=on?Brush("#193331"):Brushes.Transparent;
            btn.Foreground=Brush(on||key=="tracks"&&state?.Sub>0?"#FF5474":"#FAF7FA");
        }
    }
    void Headers()
    {
        CloseQuick();
        panelButtons.Clear();
        foreach(var group in new[]{Actions,Buttons,Sound,Views,OpenActions})group.Children.Clear();
        Stage.FlowDirection=Pane.FlowDirection=Side.FlowDirection=OpenActions.FlowDirection=prefs.Arabic?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
        Screen.FlowDirection=FlowDirection.LeftToRight;
        Hint.Text=L("اسحب فيديو هنا أو افتح ملفًا من جهازك","Drop a video here or open a local file");
        SetPlayingTitle(state?.Path);
        LayoutChrome();
        Last();
        Button Btn(Panel parent,string glyph,string title,Action action,string? label=null,bool primary=false)
        {
            var icon=new PhIcon{Kind=glyph,Size=primary?23:19,Mirrors=glyph is "arrow-left" or "arrow-right",VerticalAlignment=VerticalAlignment.Center};
            var btn = new Button{ToolTip=title,Content=icon,Style=(Style)FindResource(primary?"Primary":"Bare"),Focusable=false};
            System.Windows.Automation.AutomationProperties.SetName(btn,title);
            if(label!=null)
            {
                btn.Content=null;
                var row=new StackPanel{Orientation=Orientation.Horizontal};
                row.Children.Add(icon);
                row.Children.Add(new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center,Margin=new(10,0,10,0)});
                btn.Content=row;
                if(!primary){btn.Background=Ui.Glass.Inset;btn.Padding=new(15,12,10,12);}
            }
            btn.Click+=(_,_)=>{Wake();action();};
            parent.Children.Add(btn);return btn;
        }
        string open=L("فتح ملف","Open file"), local=L("فتح مجلد","Open folder");
        Btn(OpenActions,"folder-open",open,()=>Choose(),open,true);
        Btn(OpenActions,"film-strip",local,ChooseFolder,local).Margin=new(9,2,9,2);
        string library=L("المكتبة","Library");
        Btn(OpenActions,"rows",library,OpenLibrary,library);
        BuildCinemaHeader();
        speaker=(PhIcon)Btn(Sound,"speaker-high",L("كتم الصوت","Mute"),()=>{if(engine!=null)engine.Cmd("cycle","mute");else {prefs.Mute=!prefs.Mute;speaker.Kind=prefs.Mute?"speaker-slash":"speaker-high";}}).Content;
        volume=new Slider{Style=(System.Windows.Style)FindResource("GlassSlider"),Minimum=0,Maximum=100,Value=prefs.Volume,IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center,Width=94,Foreground=Brush("#65DFB2"),Focusable=false};
        volume.ValueChanged+=(_,_)=>{ if(!syncing){prefs.Volume=volume.Value; engine?.Set("volume",Mpv.F(volume.Value));VolumeHud();}};
        Sound.Children.Add(volume);
        previousEpisode=Btn(Buttons,"skip-back",L("السابق","Previous"),()=>Step(-1));
        Btn(Buttons,"arrow-counter-clockwise",L("رجوع 10 ثوانٍ","Back 10 s"),()=>JumpBy(-10));
        var main=playButton=Btn(Buttons,"play",L("تشغيل أو إيقاف","Play or pause")+"   Space",Toggle,null,true);
        main.Tag="Round";main.Padding=new(10);play=(PhIcon)main.Content;
        if(state is {Path.Length:>0,Paused:false})play.Kind="pause";
        Btn(Buttons,"arrow-clockwise",L("تقديم 10 ثوانٍ","Forward 10 s"),()=>JumpBy(10));
        nextEpisode=Btn(Buttons,"skip-forward",L("التالي","Next"),()=>Step(1));
        speed=new Button{Content="1×",Style=(Style)FindResource("Bare"),ToolTip=TitleFor("view"),Focusable=false};
        speed.Click+=(_,_)=>Switch("view");Views.Children.Add(speed);
        quickButton=Btn(Views,"gear-six",L("إعدادات سريعة","Quick settings"),ToggleQuick);
        shot=Btn(Views,"camera",L("التقاط صورة ونسخها (S)","Screenshot & copy (S)"),TakeScreenshot);
        miniToggle=Btn(Views,"app-window",L("المشغّل المصغر","Mini player"),Mini);
        Btn(Views,"corners-out",L("ملء الشاشة","Fullscreen")+"   F",Full);
        SetMiniControls();
    }
    void Step(int delta)
    {
        if(state==null || details==null)return;
        int i=state.Index+delta;
        if(i<0 || i>=details.Paths.Length) return;
        engine?.Send(m=>{m.Command("playlist-play-index",i.ToString());m.Set("pause","no");});
    }
    string TitleFor(string page)=>page switch
    {
        "about"=>L("حول UTA","About UTA"),
        "list"=>L("قائمة التشغيل","Playlist"),
        "subtitles"=>L("الترجمة","Subtitles"),
        "sync"=>L("مزامنة مباشرة","Live sync"),
        "tracks"=>L("الصوت والترجمة","Audio & subtitles"),
        "basic" or "basic-video" or "basic-audio" or "basic-playback"=>L("إعدادات المشغّل","Player settings"),
        "output"=>L("مخرج صوت المشغّل","Player audio output"),
        "image"=>L("الصورة والمؤثرات","Picture & shaders"),
        "view"=>L("عناصر التشغيل","Playback"),
        "info"=>L("معلومات الفيديو","Video information"),
        _=>L("الإعدادات المتقدمة","Advanced")
    };
    StackPanel? embeddedSettings;
    StackPanel? groupTarget;
    StackPanel SettingsTarget=>groupTarget??embeddedSettings??Pane;
    Expander PanelGroup(string header,bool expanded,Action build)
    {
        var host=SettingsTarget;
        var panel=new StackPanel{Margin=new(0,2,0,0)};
        var prev=groupTarget;
        groupTarget=panel;
        try{build();}
        finally{groupTarget=prev;}
        var expander=new Expander{
            Header=header,
            Foreground=Brush("#D8E6ED"),
            Content=panel,
            IsExpanded=expanded,
            Margin=new(0,8,0,0)
        };
        host.Children.Add(expander);
        return expander;
    }
    internal void OpenSidePaneForTest(string name)=>Switch(name);
    internal PlayerPrefs PrefsForTest=>prefs;
    internal StackPanel SidePaneForTest=>Pane;
    internal void EmbedSettings(StackPanel target,string section)
    {
        embeddedSettings=target;pane=section;DrawPane();
    }
    internal void EndEmbeddedSettings()
    {
        if(embeddedSettings==null)return;
        embeddedSettings=null;pane="";
    }
    void Switch(string name)
    {
        CloseQuick();
        if(embeddedSettings!=null){pane=name;DrawPane();Reveal(embeddedSettings);return;}
        if(mini)Mini();
        if(pane==name){HideSide();return;}
        pane=name;
        if(engine!=null){engine.Inspecting=name is "info" or "list" or "tracks";if(engine.Inspecting)engine.Send(_=>{});}
        Side.Visibility=Visibility.Visible;
        Scroll.ScrollToTop();
        HighlightActivePane();
        DrawPane();
        Reveal(Scroll);
        Wake();
    }
    void HideSide(object? sender=null,RoutedEventArgs? e=null)
    {
        CancelSubtitleJob();
        groupTarget=null;
        if(engine!=null)engine.Inspecting=false;
        EndEmbeddedSettings();pane="";HighlightActivePane();Side.Visibility=Visibility.Collapsed;SettingsTarget.Children.Clear();Wake();
    }
    void DrawPane()
    {
        CancelSubtitleJob();
        groupTarget=null;
        SettingsTarget.Children.Clear();
        SampleHost.Child=null;
        SampleHost.Visibility=Visibility.Collapsed;
        sampleText=null;
        SideTitle.Text=TitleFor(pane);
        switch(pane)
        {
            case "share-more": case "share-tracks": case "share-audio": case "share-image":
                string key=pane[6..];
                SideTitle.Text=panelButtons[key].ToolTip.ToString();
                BuildChoices(key);
                break;
            case "share-quick":
                SideTitle.Text=L("إعدادات سريعة","Quick settings");
                SettingsTarget.Children.Add(QuickPanel(details?.Audio??[],details?.Subs??[],state?.Audio??-1,state?.Sub??-1));
                break;
            case "basic": case "basic-video": case "basic-audio": case "basic-playback": BasicPane(); break;
            case "output": OutputPane(); break;
            case "about": AboutPane(); break;
            case "list": QueuePane(); break;
            case "tracks": TracksPane(); break;
            case "sync": SyncPane(); break;
            case "subtitles": SubtitlePane(); break;
            case "view": ViewPane(); break;
            case "image": ImagePane(); break;
            case "info":
                info=Label(details?.Info??"—",true);
                info.FlowDirection=FlowDirection.LeftToRight;info.FontFamily=new("Consolas");info.LineHeight=23;
                Row(TitleFor("image")+"   Ctrl+J",()=>Switch("image"));
                break;
            case "advanced": AdvancedPane(); break;
        }
    }
    TextBlock Label(string text,bool light=false)
    {
        var label=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=13,Margin=new(2,13,2,6),
            Foreground=Brush(light?"#D8E6ED":"#9CADBD")};
        SettingsTarget.Children.Add(label);return label;
    }
    Button Row(string text,Action action,bool selected=false)
    {
        var btn=new Button{Content=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap},HorizontalContentAlignment=HorizontalAlignment.Stretch,
            HorizontalAlignment=HorizontalAlignment.Stretch,Background=Ui.Glass.Inset,Padding=new(14,11,14,11),Margin=new(0,3,0,3)};
        if(selected){btn.Foreground=Brush("#79EBC2");btn.Background=Brush("#183A32");}
        btn.Click+=(_,_)=>{
            try{action();}catch(Exception ex){Error(ex.Message);}
        };
        SettingsTarget.Children.Add(btn);return btn;
    }
    void Pair(string a,Action actA,string b,Action actB)
    {
        var line=new System.Windows.Controls.Primitives.UniformGrid{Columns=2};
        foreach(var (label,action) in new[]{(a,actA),(b,actB)})
        {
            var button=new Button{Content=label,Padding=new(5,9,5,9)};
            button.Click+=(_,_)=>{try{action();}catch(Exception ex){Error(ex.Message);}};line.Children.Add(button);
        }
        SettingsTarget.Children.Add(line);
    }
    void Choice(string title,string[] labels,int selected,Action<int> changed,bool left=false,string icon="stack")
    {
        bool basic=pane.StartsWith("basic");
        if(!basic)Label(title);
        var combo=new ComboBox{ItemsSource=labels,SelectedIndex=selected,HorizontalAlignment=HorizontalAlignment.Stretch,MinHeight=33,MaxDropDownHeight=300};
        if(left)combo.FlowDirection=FlowDirection.LeftToRight;
        combo.SelectionChanged+=(_,_)=>{if(combo.SelectedIndex>=0){changed(combo.SelectedIndex);Shell.Focus();}};
        if(!basic){SettingsTarget.Children.Add(combo);return;}
        var row=new Grid{Margin=new(2,10,2,10)};
        row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        row.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        row.RowDefinitions.Add(new(){Height=GridLength.Auto});
        row.RowDefinitions.Add(new(){Height=GridLength.Auto});
        var heading=new DockPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new(0,4,4,4)};
        heading.Children.Add(new PhIcon{Kind=icon,Size=19,Foreground=Brush("#65E7B9"),Margin=new(0,0,11,0),VerticalAlignment=VerticalAlignment.Center});
        heading.Children.Add(new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center});
        combo.Foreground=Brush("#65E7B9");combo.Background=Ui.Glass.Field;combo.BorderBrush=Ui.Glass.Line;
        System.Windows.Automation.AutomationProperties.SetName(combo,title);
        row.Children.Add(heading);row.Children.Add(combo);
        row.SizeChanged+=(_,e)=>{
            if(!e.WidthChanged)return;
            bool compact=e.NewSize.Width<475;
            Grid.SetColumnSpan(heading,compact?2:1);
            Grid.SetColumn(combo,compact?0:1);Grid.SetColumnSpan(combo,compact?2:1);Grid.SetRow(combo,compact?1:0);
        };
        SettingsTarget.Children.Add(new Border{Child=row,BorderThickness=new(0,0,0,1),BorderBrush=Brush("#393D44")});
    }
    void Range(string title,double min,double max,double step,double value,Action<double> change)
    {
        var label=Label(title+"    "+Mpv.F(value));
        var slider=new Slider{Style=(System.Windows.Style)FindResource("GlassSlider"),Minimum=min,Maximum=max,Value=value,IsSnapToTickEnabled=true,TickFrequency=step,
            FlowDirection=FlowDirection.LeftToRight,IsMoveToPointEnabled=true,Focusable=false};
        slider.ValueChanged+=(_,_)=>{label.Text=title+"    "+Mpv.F(slider.Value);change(slider.Value);};
        SettingsTarget.Children.Add(slider);
    }
    void Flag(string title,bool current,Action<bool> change)
    {
        var box=new CheckBox{Content=title,IsChecked=current,Style=(Style)FindResource("PreferenceSwitch")};
        box.Click+=(_,_)=>change(box.IsChecked==true); SettingsTarget.Children.Add(box);
    }
    void QueuePane()
    {
        Pair(L("إضافة ملفات","Add files"),()=>Choose(true),L("فتح مجلد","Folder"),ChooseFolder);
        Flag(L("تشغيل التالي تلقائيًا","Auto-play next"),prefs.Next,SetAutoNext);
        var marks=new ProgressStore(folder).Read();
        if(details is {Paths.Length:>0} data)
        {
            QueueRows(data,state,currentPlan,marks,index=>PlayQueued(engine,index));
            if(state is {Index:>=0} s)
            {
                Pair(L("تحريك لأعلى","Move up"),()=>{if(s.Index>0)engine?.Cmd("playlist-move",s.Index.ToString(),(s.Index-1).ToString());},
                     L("إزالة من القائمة","Remove"),()=>engine?.Cmd("playlist-remove",s.Index.ToString()));
            }
        }
        Label(L("متابعة المشاهدة","Continue watching"));
        if(currentPlan!=null)
        {
            Row(L("تخطّي المقدمة","Skip intro"),()=>SkipSegment(false));
            Row(L("تخطّي النهاية","Skip ending"),()=>SkipSegment(true));
        }
        foreach(var mark in marks.Where(m=>File.Exists(m.Path)).Take(20))
            Row(Clock(mark.Position)+"   "+Path.GetFileName(mark.Path),()=>Play(new([mark.Path],category)));
    }
    void TracksPane()
    {
        void Tracks(string title,Track[] tracks,int current,string key,bool none)
        {
            if(none)tracks=[new(-1,L("إيقاف","Off")),..tracks];
            if(tracks.Length==0)return;
            Choice(title,tracks.Select(t=>t.Label).ToArray(),Array.FindIndex(tracks,t=>t.Id==current),
                i=>{
                    if(key=="chapter")engine?.Set(key,tracks[i].Id.ToString());
                    else engine?.TrackOption(key,tracks[i].Id<0?"no":tracks[i].Id.ToString());
                });
        }
        Tracks(L("الصوت","Audio"),details?.Audio??[],state?.Audio??-1,"aid",true);

        Tracks(L("الترجمة","Subtitles"),details?.Subs??[],state?.Sub??-1,"sid",true);
        Tracks(L("ترجمة ثانية","Secondary subtitles"),details?.Subs.Where(t=>t.Id!=state?.Sub).ToArray()??[],state?.Secondary??-1,"secondary-sid",true);

        bool hasSub=state is {Path.Length:>0} && details?.Subs.Any(t=>t.Id==state.Sub)==true;
        var syncContent=new StackPanel{Orientation=Orientation.Horizontal};
        syncContent.Children.Add(new PhIcon{Kind="waveform",Size=18,Foreground=Brush(hasSub?"#65DFB2":"#9CADBD"),VerticalAlignment=VerticalAlignment.Center});
        syncContent.Children.Add(new TextBlock{Text=hasSub?TitleFor("sync"):TitleFor("sync")+"  ·  "+L("اختر ترجمة أولًا","Select a subtitle first"),
            Margin=new(9,0,0,0),FontWeight=hasSub?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center});
        var syncBtn=new Button{Content=syncContent,HorizontalContentAlignment=HorizontalAlignment.Left,HorizontalAlignment=HorizontalAlignment.Stretch,
            Background=Brush(hasSub?"#193331":"#22252B"),Foreground=Brush(hasSub?"#F2F7FF":"#9CADBD"),
            BorderBrush=hasSub?Brush("#65DFB2"):Brushes.Transparent,BorderThickness=new(hasSub?1:0),
            Padding=new(hasSub?13:14,hasSub?10:11,hasSub?13:14,hasSub?10:11),Margin=new(0,3,0,3),IsEnabled=hasSub};
        syncBtn.Click+=(_,_)=>Switch("sync");
        SettingsTarget.Children.Add(syncBtn);
        Pair(L("+ ترجمة","+ Subtitle"),()=>{
            var files=Pick("Subtitles|"+string.Join(';',LocalFiles.Sub.Select(ext=>"*"+ext))+"|All files|*.*");
            if(files.Length>0)Files(files);
        },L("+ صوت","+ Audio"),()=>{foreach(string file in Pick())engine?.Cmd("audio-add",file,"select");});
        Tracks(L("الفصول","Chapters"),details?.Chapters??[],state?.Chapter??-1,"chapter",false);
        AddSample();
        SubtitleSizeControl(compact:true);
        SubtitlePositionControl();
        var quickActions=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Margin=new(0,4,0,4)};
        var styleContent=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        styleContent.Children.Add(new PhIcon{Kind="palette",Size=16,Foreground=Brush("#65DFB2"),VerticalAlignment=VerticalAlignment.Center});
        styleContent.Children.Add(new TextBlock{Text=L("مظهر الترجمة","Subtitle style"),Margin=new(7,0,0,0),VerticalAlignment=VerticalAlignment.Center});
        var styleBtn=new Button{Content=styleContent,HorizontalContentAlignment=HorizontalAlignment.Center,
            Background=Ui.Glass.Inset,BorderBrush=Brush("#343942"),BorderThickness=new(1),Padding=new(8,9,8,9),Margin=new(0,2,3,2)};
        styleBtn.Click+=(_,_)=>Switch("subtitles");
        var toggleBtn=new Button{Content=L("إخفاء / إظهار","Toggle subs"),HorizontalContentAlignment=HorizontalAlignment.Center,
            Background=Ui.Glass.Inset,BorderBrush=Brush("#343942"),BorderThickness=new(1),Padding=new(8,9,8,9),Margin=new(3,2,0,2)};
        toggleBtn.Click+=(_,_)=>engine?.Cmd("cycle","sub-visibility");
        quickActions.Children.Add(styleBtn);
        quickActions.Children.Add(toggleBtn);
        SettingsTarget.Children.Add(quickActions);
        var timingPanel=new StackPanel{Margin=new(0,4,0,0)};
        Slider TimingRange(string title,double min,double max,double step,double value,Action<double> change)
        {
            var label=new TextBlock{Text=title+"    "+Mpv.F(value),TextWrapping=TextWrapping.Wrap,FontSize=13,Margin=new(2,10,2,4),Foreground=Brush("#9CADBD")};
            timingPanel.Children.Add(label);
            var slider=new Slider{Style=(System.Windows.Style)FindResource("GlassSlider"),Minimum=min,Maximum=max,Value=value,IsSnapToTickEnabled=true,TickFrequency=step,
                FlowDirection=FlowDirection.LeftToRight,IsMoveToPointEnabled=true,Focusable=false};
            slider.ValueChanged+=(_,_)=>{label.Text=title+"    "+Mpv.F(slider.Value);change(slider.Value);};
            timingPanel.Children.Add(slider);
            return slider;
        }
        var audioDelay=TimingRange(L("تأخير الصوت (ث)","Audio delay (s)"),-5,5,.05,state?.AudioDelay??0,d=>engine?.TrackOption("audio-delay",Mpv.F(d)));
        var subDelay=TimingRange(L("تأخير الترجمة (ث)","Subtitle delay (s)"),-30,30,.1,state?.SubDelay??0,d=>engine?.TrackOption("sub-delay",Mpv.F(d)));
        var steps=new System.Windows.Controls.Primitives.UniformGrid{
            Columns=4,FlowDirection=FlowDirection.LeftToRight,Margin=new(0,4,0,2)};
        foreach(var delta in new[]{-.5,-.1,.1,.5})
        {
            string amount=delta.ToString("+0.0;-0.0",System.Globalization.CultureInfo.InvariantCulture);
            var button=new Button{Content=amount,FontSize=14,FontWeight=FontWeights.SemiBold,
                Background=Ui.Glass.Inset,BorderBrush=Ui.Glass.Line,BorderThickness=new(1),
                Padding=new(2,8,2,8),Margin=new(2,0,2,0),HorizontalContentAlignment=HorizontalAlignment.Center,
                ToolTip=L("تأخير الترجمة","Subtitle delay")+"   \u200E"+amount+" s"};
            // The slider owns pending edits. MPV may still be reporting the previous value.
            button.Click+=(_,_)=>subDelay.Value=Math.Clamp(Math.Round(subDelay.Value+delta,4),subDelay.Minimum,subDelay.Maximum);
            steps.Children.Add(button);
        }
        timingPanel.Children.Add(steps);
        var resetSync=new Button{Content=L("تصفير المزامنة","Reset sync"),Background=Ui.Glass.Inset,Padding=new(10,8,10,8),Margin=new(0,8,0,2)};
        resetSync.Click+=(_,_)=>{audioDelay.Value=0;subDelay.Value=0;};
        timingPanel.Children.Add(resetSync);
        bool hasDelay=Math.Abs(state?.AudioDelay??0)>0.01||Math.Abs(state?.SubDelay??0)>0.01;
        SettingsTarget.Children.Add(new Expander{
            Header=L("التوقيت والتأخير","Timing & delay"),
            Foreground=Brush("#D8E6ED"),
            Content=timingPanel,
            IsExpanded=hasDelay,
            Margin=new(0,8,0,0)
        });
    }
    void SpeedControl()
    {
        double[] quickSpeeds=[.75,1,1.25,1.5,2];
        double currentSpeed=state?.Speed??prefs.PlaybackSpeed;
        var speedLabel=Label(L("السرعة","Speed")+"    \u200E"+Mpv.F(currentSpeed)+"×\u200E");
        var speedPills=new System.Windows.Controls.Primitives.UniformGrid{Columns=5,Margin=new(0,0,0,4),FlowDirection=FlowDirection.LeftToRight};
        var pillButtons=new List<(double Value,Button Button)>();
        var speedSlider=new Slider{Style=(System.Windows.Style)FindResource("GlassSlider"),Minimum=.25,Maximum=4,Value=currentSpeed,IsSnapToTickEnabled=true,TickFrequency=.05,
            FlowDirection=FlowDirection.LeftToRight,IsMoveToPointEnabled=true,Focusable=false};
        bool updatingSpeed=false;
        void RefreshSpeedUi(double value)
        {
            speedLabel.Text=L("السرعة","Speed")+"    \u200E"+Mpv.F(value)+"×\u200E";
            foreach(var (preset,btn) in pillButtons)
            {
                bool active=Math.Abs(preset-value)<0.01;
                btn.Background=active?Ui.Glass.Selected:Ui.Glass.Inset;
                btn.Foreground=Brush(active?"#65DFB2":"#E4E9F1");
                btn.BorderBrush=active?Brush("#65DFB2"):Brush("#343942");
                btn.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
            }
        }
        void ApplySpeed(double value)
        {
            if(updatingSpeed)return;
            updatingSpeed=true;
            try
            {
                prefs.PlaybackSpeed=value;
                engine?.Set("speed",Mpv.F(value));
                SavePrefs();
                speedSlider.Value=value;
                RefreshSpeedUi(value);
            }
            finally{updatingSpeed=false;}
        }
        foreach(double s in quickSpeeds)
        {
            double target=s;
            var btn=Pill($"{Mpv.F(target)}×",Math.Abs(target-currentSpeed)<0.01,()=>ApplySpeed(target));
            pillButtons.Add((target,btn));
            speedPills.Children.Add(btn);
        }
        speedSlider.ValueChanged+=(_,_)=>ApplySpeed(speedSlider.Value);
        SettingsTarget.Children.Add(speedPills);
        SettingsTarget.Children.Add(speedSlider);
    }
    void ViewPane()
    {
        SpeedControl();

        Flag(L("دائمًا في المقدمة","Always on top"),Topmost,v=>Topmost=v);
        Pair(L("المشغّل المصغر","Mini player"),Mini,L("مجلد اللقطات","Screenshots"),()=>OpenPath(Path.Combine(folder,"Screenshots")));

        var framePanel=new StackPanel{Margin=new(0,2,0,0)};
        var stepPair=new System.Windows.Controls.Primitives.UniformGrid{Columns=2,Margin=new(0,4,0,2)};
        foreach(var (label,action) in new[]{(L("الإطار السابق","Previous frame"),(Action)(()=>engine?.Cmd("frame-back-step"))),(L("الإطار التالي","Next frame"),()=>engine?.Cmd("frame-step"))})
        {
            var button=new Button{Content=label,Padding=new(5,9,5,9)};
            button.Click+=(_,_)=>{try{action();}catch(Exception ex){Error(ex.Message);}};
            stepPair.Children.Add(button);
        }
        framePanel.Children.Add(stepPair);
        string[] aspects=["no","16:9","4:3","2.35","1:1"];
        framePanel.Children.Add(new TextBlock{Text=L("نسبة العرض","Aspect ratio"),TextWrapping=TextWrapping.Wrap,FontSize=13,Margin=new(2,10,2,4),Foreground=Brush("#9CADBD")});
        var aspectCombo=new ComboBox{ItemsSource=new[]{L("تلقائي","Auto"),"16:9","4:3","2.35:1","1:1"},
            SelectedIndex=Math.Max(0,Array.IndexOf(aspects,state?.Aspect)),HorizontalAlignment=HorizontalAlignment.Stretch,MinHeight=33,MaxDropDownHeight=300};
        aspectCombo.SelectionChanged+=(_,_)=>{if(aspectCombo.SelectedIndex>=0){engine?.Set("video-aspect-override",aspects[aspectCombo.SelectedIndex]);Shell.Focus();}};
        framePanel.Children.Add(aspectCombo);
        double currentZoom=state?.Zoom??0;
        var zoomLabel=new TextBlock{Text=L("التكبير","Zoom")+"    "+Mpv.F(currentZoom),TextWrapping=TextWrapping.Wrap,FontSize=13,Margin=new(2,10,2,4),Foreground=Brush("#9CADBD")};
        var zoomSlider=new Slider{Style=(System.Windows.Style)FindResource("GlassSlider"),Minimum=-1,Maximum=2,Value=currentZoom,IsSnapToTickEnabled=true,TickFrequency=.05,
            FlowDirection=FlowDirection.LeftToRight,IsMoveToPointEnabled=true,Focusable=false};
        zoomSlider.ValueChanged+=(_,_)=>{zoomLabel.Text=L("التكبير","Zoom")+"    "+Mpv.F(zoomSlider.Value);engine?.Set("video-zoom",Mpv.F(zoomSlider.Value));};
        framePanel.Children.Add(zoomLabel);
        framePanel.Children.Add(zoomSlider);
        var resetZoom=new Button{Content=L("إعادة التكبير","Reset zoom"),Background=Ui.Glass.Inset,Padding=new(10,8,10,8),Margin=new(0,8,0,2)};
        resetZoom.Click+=(_,_)=>{zoomSlider.Value=0;engine?.Set("video-zoom","0");};
        framePanel.Children.Add(resetZoom);
        bool hasFrameEdits=Math.Abs(currentZoom)>0.01||(state?.Aspect is {Length:>0}&&state.Aspect!="no");
        SettingsTarget.Children.Add(new Expander{
            Header=L("الإطار والتكبير","Frame & zoom"),
            Foreground=Brush("#D8E6ED"),
            Content=framePanel,
            IsExpanded=hasFrameEdits,
            Margin=new(0,8,0,0)
        });
        var shortcuts=Label("Space  ·  ← →  ·  F  ·  Esc  ·  Ctrl+O  ·  Ctrl + / − / 0");
        shortcuts.FlowDirection=FlowDirection.LeftToRight;
        shortcuts.TextAlignment=TextAlignment.Center;
    }
}
