using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using UTA.Ui;

namespace UTA.Player;

public partial class PlayerWindow
{
    ContextMenu? headerMenu;
    bool HeaderMenuOpen=>headerMenu?.IsOpen==true;
    internal ContextMenu CreateGlassMenu(bool arabic)
    {
        var menu=new ContextMenu{
            Style=(Style)FindResource("GlassMenu"),
            Background=Glass.Popup,Foreground=Brushes.White,BorderBrush=Glass.Edge,
            BorderThickness=new(1),MinWidth=232,Padding=new(6),FontFamily=FontFamily,
            FontSize=14,FlowDirection=arabic?FlowDirection.RightToLeft:FlowDirection.LeftToRight,
            MaxHeight=Math.Max(260,SystemParameters.WorkArea.Height-56)
        };
        menu.Resources[typeof(MenuItem)]=FindResource("GlassMenuItem");
        menu.Resources["SubMenuAnimation"]=SystemParameters.ClientAreaAnimation?PopupAnimation.Fade:PopupAnimation.None;
        menu.Resources["MenuHeight"]=menu.MaxHeight;
        var line=new Style(typeof(Separator));
        line.Setters.Add(new Setter(HeightProperty,1d));
        line.Setters.Add(new Setter(MarginProperty,new Thickness(11,5,11,5)));
        line.Setters.Add(new Setter(BackgroundProperty,Glass.Line));
        menu.Resources[typeof(Separator)]=line;
        menu.Opened+=(_,_)=>Reveal(menu);
        return menu;
    }

    void BackToTitle(object sender,RoutedEventArgs e)=>Navigate("back");

    void BuildCinemaHeader()
    {
        GoBack.ToolTip=L("رجوع","Back")+"   Alt+←";
        System.Windows.Automation.AutomationProperties.SetName(GoBack,GoBack.ToolTip.ToString()!);
        var strip=new StackPanel{Orientation=Orientation.Horizontal};
        void Tool(string key,string glyph,string title)
        {
            var button=new Button{Style=(Style)FindResource("Bare"),ToolTip=title,Width=42,Height=34,Padding=new(0),
                Tag="Round",Margin=new(1),Focusable=false,Foreground=Brushes.White,
                Content=glyph==""?(object)new TextBlock{Text="•••",FontSize=15}:new PhIcon{Kind=glyph,Size=21}};
            System.Windows.Automation.AutomationProperties.SetName(button,title);
            button.Click+=(_,_)=>OpenHeaderMenu(button,key);
            strip.Children.Add(button);
            panelButtons[key]=button;
        }
        Tool("tracks","closed-captioning",TitleFor("subtitles"));
        Tool("audio","waveform",L("الصوت","Audio"));
        Tool("image","sparkle",L("جودة الفيديو","Picture quality"));
        Tool("more","",L("المزيد","More"));
        Actions.Children.Add(new Border{Child=strip,BorderThickness=new(1),BorderBrush=Glass.Rim,CornerRadius=new(25),
            Background=Brush("#8C231F26"),Padding=new(5,2,5,2)});
        Actions.Children.Add(new Border{Width=1,Height=22,Background=Brush("#60FFFFFF"),Margin=new(14,0,9,0),
            VerticalAlignment=VerticalAlignment.Center});
        Actions.Children.Add(WindowCommands(true));
        HighlightActivePane();
    }



    void OpenHeaderMenu(Button anchor,string key)
    {
        Wake();
        CloseQuick();
        if(headerMenu!=null)headerMenu.IsOpen=false;
        if(floating){Switch("share-"+key);return;}
        var menu=headerMenu=HeaderChoices(key);
        menu.PlacementTarget=anchor;
        menu.Placement=PlacementMode.Custom;
        menu.CustomPopupPlacementCallback=(size,target,_)=>[
            new CustomPopupPlacement(new Point(target.Width-size.Width, target.Height+8),PopupPrimaryAxis.Horizontal)];
        menu.Closed+=(_,_)=>{
            if(headerMenu!=menu)return;
            headerMenu=null;
            HighlightActivePane();
        };
        HighlightActivePane();
        menu.IsOpen=true;
    }

    internal ContextMenu HeaderChoices(string key)
    {
        var menu=CreateGlassMenu(prefs.Arabic);
        menu.MaxWidth=Math.Clamp(Shell.ActualWidth*.55,300,510);
        BuildChoices(key,menu);
        return menu;
    }

    void BuildChoices(string key,ContextMenu? menu=null)
    {
        void Item(string icon,string label,Action action,bool selected=false)
        {
            if(menu==null)
            {
                Row((selected?"✓  ":"")+label,()=>{HideSide();action();},selected);
                return;
            }
            var item=new MenuItem{Header=new TextBlock{Text=label,TextTrimming=TextTrimming.CharacterEllipsis,
                MaxWidth=menu.MaxWidth-80,ToolTip=label},Icon=new PhIcon{Kind=icon,Size=17},IsChecked=selected};
            System.Windows.Automation.AutomationProperties.SetName(item,label);
            item.Click+=(_,_)=>action();
            menu.Items.Add(item);
        }
        void Divide()
        {
            if(menu!=null)menu.Items.Add(new Separator());
            else SettingsTarget.Children.Add(new Border{Height=1,Margin=new(4,8,4,8),Background=Glass.Line});
        }
        if(key is "tracks" or "audio")
        {
            bool subs=key=="tracks";
            var tracks=(subs?details?.Subs:details?.Audio)??[];
            int current=(subs?state?.Sub:state?.Audio)??-1;
            string option=subs?"sid":"aid";
            if(tracks.Length>0)
            {
                Item("minus",L("إيقاف","Off"),()=>engine?.TrackOption(option,"no"),current<=0);
                foreach(var track in tracks)
                    Item(subs?"closed-captioning":"waveform",track.Label,()=>engine?.TrackOption(option,track.Id.ToString()),track.Id==current);
                Divide();
            }
            Item("gear-six",TitleFor("tracks"),()=>Switch("tracks"));
            if(subs&&current>0)Item("waveform",TitleFor("sync"),()=>Switch("sync"));
            if(!subs)Item("speaker-high",TitleFor("output"),()=>Switch("output"));
        }
        else if(key=="image")
        {
            foreach(var preset in Picture.Presets)
                Item("sparkle",preset,()=>{SelectQuality(preset);if(pane is "image" or "basic-video" or "basic")DrawPane();},preset==ActivePicture.Preset);
            Divide();
            Item("palette",TitleFor("image"),()=>Switch("image"));
        }
        else
        {
            Item("app-window",L("الرئيسية","Home"),()=>Navigate("home"));
            Item("stack",L("المكتبة","Library"),OpenLibrary);
            Item("rows",L("الحلقات","Episodes"),()=>Navigate("episodes"));
            Item("film-strip",TitleFor("list"),()=>Switch("list"));
            Item("folder-open",L("فتح ملف","Open file")+"   Ctrl+O",()=>Choose());
            Divide();
            Item("gauge",TitleFor("view")+"   "+speed.Content,()=>Switch("view"));
            Item("gear-six",L("إعدادات سريعة","Quick settings"),ToggleQuick);
            if(VideoActive)
            {
                Item("camera",L("التقاط صورة ونسخها","Screenshot & copy")+"   S",TakeScreenshot);
                Item("app-window",L("المشغّل المصغر","Mini player"),Mini);
            }
            Item("info",TitleFor("info"),()=>Switch("info"));
            Item("gear-six",TitleFor("basic"),()=>Switch("basic-video"));
            Divide();
            Item("chats-circle",prefs.Arabic?"English":"العربية",()=>{
                prefs.Arabic=!prefs.Arabic;Headers();if(pane!="")DrawPane();
            });
        }
    }
}
