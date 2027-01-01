using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using UTA.Ui;

namespace UTA.Library;

internal sealed partial class Hub
{
    Grid ResumeCard(Asset[] title,Asset file,Border poster)
    {
        poster.Height=184;
        poster.CornerRadius=new(15);
        var layout=new Grid{Width=328,Children={poster}};
        var fade=new LinearGradientBrush(Color.FromArgb(18,6,8,12),Color.FromArgb(242,6,8,12),90);
        fade.GradientStops.Insert(1,new(Color.FromArgb(15,6,8,12),.32));
        fade.GradientStops.Insert(2,new(Color.FromArgb(169,6,8,12),.69));
        layout.Children.Add(new Border{CornerRadius=new(15),Background=fade,BorderBrush=Glass.Edge,
            BorderThickness=new(1),IsHitTestVisible=false});
        var footer=new StackPanel{Margin=new(15,0,15,14),VerticalAlignment=VerticalAlignment.Bottom};
        var line=new DockPanel{Margin=new(0,0,0,12)};
        var play=Glass.Panel(new PhIcon{Kind="play",Size=20,Foreground=B(mint),
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center},new(0),22);
        play.Width=play.Height=40;
        play.VerticalAlignment=VerticalAlignment.Center;
        play.Margin=new(0,0,12,0);
        DockPanel.SetDock(play,Dock.Left);
        line.Children.Add(play);
        var view=View(file);
        string subtitle=file.Name.Episode>0?EpisodeLabel(file):Label(file.Kind);
        double progress=0;
        if(view is {Duration:>0,Seconds:>0})
        {
            progress=view.Seconds/view.Duration;
            int left=(int)Math.Ceiling(Math.Max(0,view.Duration-view.Seconds)/60);
            subtitle+="   ·   "+L($"متبقي {left} د",$"{left} min left");
        }
        else subtitle+="   ·   "+L("التالي","Up next");
        var labels=new StackPanel();
        foreach(var text in new[]{T(TitleOf(title),17,"#FFFFFF",true),T(subtitle,13,"#DEE3ED")})
        {
            text.TextWrapping=TextWrapping.NoWrap;
            text.TextTrimming=TextTrimming.CharacterEllipsis;
            text.Margin=new(0,1,0,1);
            labels.Children.Add(text);
        }
        line.Children.Add(labels);
        footer.Children.Add(line);
        if(progress>0)
        {
            var bar=WatchLine("resume",file.Path,progress);
            bar.Margin=new(0);
            footer.Children.Add(bar);
        }
        layout.Children.Add(footer);
        var tile=new Grid{Margin=new(6,6,6,8)};
        var start=Btn(layout,()=>Play(title,file,true));start.Margin=new(0);start.Padding=new(0);
        start.Background=Brushes.Transparent;start.ToolTip=TitleOf(title);
        tile.Children.Add(start);
        var menu=AttachTitleMenu(tile,title,true);
        menu.HorizontalAlignment=HorizontalAlignment.Right;menu.VerticalAlignment=VerticalAlignment.Top;
        menu.Background=Glass.Surface;menu.BorderBrush=Glass.Edge;menu.BorderThickness=new(1);
        menu.Margin=new(11);menu.Padding=new(8,2,8,5);
        tile.Children.Add(menu);
        Owner.CardMotion(tile);
        void Fit()
        {
            double width=body.ActualWidth;
            if(width<=0)return;
            int columns=Math.Clamp((int)((width+12)/320),1,5);
            layout.Width=Math.Clamp(Math.Floor(width/columns)-14,240,448);
            poster.Height=Math.Round(layout.Width*9/16);
        }
        void Resize(object sender,SizeChangedEventArgs e)=>Fit();
        tile.Loaded+=(_,_)=>{body.SizeChanged+=Resize;Fit();};
        tile.Unloaded+=(_,_)=>body.SizeChanged-=Resize;
        return tile;
    }
    // Library rows are rebuilt on a metadata refresh. Remember only the last fraction,
    // never the visuals, so unchanged titles don't animate on every refresh.
    readonly Dictionary<(string surface,string path),double> watchFills=[];
    Border WatchLine(string surface,string path,double fraction)
    {
        fraction=double.IsFinite(fraction)?Math.Clamp(fraction,0,1):0;
        var scale=new ScaleTransform(fraction,1);
        var line=new Border{Height=4,CornerRadius=new(2),Background=B("#625C6168"),Margin=new(8,6,12,3),
            Child=new Border{CornerRadius=new(2),Background=B(mint),RenderTransform=scale}};
        line.Loaded+=OnLoaded;
        void OnLoaded(object sender,RoutedEventArgs e)
        {
            line.Loaded-=OnLoaded;
            var key=(surface,path);
            double from=watchFills.GetValueOrDefault(key);
            if(watchFills.Count>=768&&!watchFills.ContainsKey(key))watchFills.Remove(watchFills.Keys.First());
            watchFills[key]=fraction;
            if(!Owner.DialogMotion||!line.IsVisible||!scroll.IsAncestorOf(line)||Math.Abs(from-fraction)*line.ActualWidth<1)return;
            var origin=line.TranslatePoint(new Point(),scroll);
            if(origin.Y<0||origin.Y>scroll.ActualHeight||origin.X<0||origin.X>scroll.ActualWidth)return;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(from,fraction,TimeSpan.FromMilliseconds(210)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
        }
        return line;
    }
    static Button IconAction(string kind,string text,Action action,bool accent=false,bool mirrors=false)
    {
        var content=new StackPanel{Orientation=Orientation.Horizontal};
        content.Children.Add(new PhIcon{Kind=kind,Size=18,Mirrors=mirrors,VerticalAlignment=VerticalAlignment.Center});
        content.Children.Add(new TextBlock{Text=text,Margin=new(9,0,0,0),FontWeight=FontWeights.SemiBold});
        return Btn(content,action,accent);
    }
    static Button OutlinedAction(string kind,string text,Action action,string? tooltip=null)
    {
        var button=IconAction(kind,text,action);
        button.Background=B("#193331");
        button.BorderBrush=B(mint);
        button.BorderThickness=new(1);
        button.Padding=new(13,7,13,7);
        if(button.Content is StackPanel content && content.Children[0] is PhIcon icon)icon.Foreground=B(mint);
        if(tooltip!=null)button.ToolTip=tooltip;
        return button;
    }
    Button PlayRing(Action run)
    {
        var ring=new Border{Width=30,Height=30,CornerRadius=new(15),BorderBrush=B(mint),BorderThickness=new(2),
            Child=new PhIcon{Kind="play",Size=16,Foreground=B(mint),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
        var play=Btn(ring,run);
        play.Background=Brushes.Transparent;play.Padding=new(6);
        play.ToolTip=L("تشغيل","Play");
        System.Windows.Automation.AutomationProperties.SetName(play,play.ToolTip.ToString());
        return play;
    }
    static Border MediaRow(UIElement content)=>new(){Child=content,BorderBrush=Glass.Line,BorderThickness=new(0,0,0,1),
        Margin=new(8,0,8,0),Padding=new(0,11,0,11)};
    string EpisodeLabel(Asset f)
    {
        if(f.Name.Episode<=0||f.Name.Part!=""||f.Name.End>f.Name.Episode)return f.Name.Slot;
        return (f.Name.Season>0?L("الموسم ","Season ")+f.Name.Season+"  ·  ":"")+L("الحلقة ","Episode ")+f.Name.Episode;
    }
}
