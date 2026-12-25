using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UTA.Ui;

namespace UTA.Library;

internal sealed partial class Hub
{
    Grid ResumeCard(Asset[] title,Asset file,Border poster)
    {
        poster.Height=168;
        var preview=new Grid{Children={poster}};
        preview.Children.Add(new Border{CornerRadius=new(10),IsHitTestVisible=false,
            Background=new LinearGradientBrush(Color.FromArgb(0,0,0,0),Color.FromArgb(136,0,0,0),90)});
        var play=new Border{Background=B("#BC111318"),BorderBrush=B("#ACFFFFFF"),BorderThickness=new(1),
            Width=34,Height=34,CornerRadius=new(17),Margin=new(14,0,14,24),VerticalAlignment=VerticalAlignment.Bottom,
            HorizontalAlignment=HorizontalAlignment.Right,Child=new PhIcon{Kind="play",Size=18,Foreground=Brushes.White,
            HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
        preview.Children.Add(play);
        var view=View(file);
        string subtitle=file.Name.Episode>0?EpisodeLabel(file):Label(file.Kind);
        if(view is {Duration:>0,Seconds:>0})
        {
            var bar=WatchLine(view.Seconds/view.Duration);
            bar.VerticalAlignment=VerticalAlignment.Bottom;bar.Margin=new(12,0,12,12);preview.Children.Add(bar);
            int left=(int)Math.Ceiling(Math.Max(0,view.Duration-view.Seconds)/60);
            subtitle+="   ·   "+L($"متبقي {left} د",$"{left} min left");
        }
        else subtitle+="   ·   "+L("التالي","Up next");
        var heading=T(TitleOf(title),17,"#F5F8FC",true);
        heading.TextWrapping=TextWrapping.NoWrap;heading.TextTrimming=TextTrimming.CharacterEllipsis;
        heading.Margin=new(4,8,44,0);
        var info=T(subtitle,13,muted);info.Margin=new(4,4,4,2);
        var layout=new StackPanel{Width=290,Children={preview,heading,info}};
        var tile=new Grid{Margin=new(6,6,6,8)};
        var start=Btn(layout,()=>Play(title,file,true));start.Margin=new(0);start.Padding=new(0);
        start.Background=Brushes.Transparent;start.ToolTip=TitleOf(title);
        tile.Children.Add(start);
        var menu=AttachTitleMenu(tile,title,true);
        menu.HorizontalAlignment=HorizontalAlignment.Right;menu.VerticalAlignment=VerticalAlignment.Bottom;
        menu.Background=Brushes.Transparent;menu.Margin=new(0,0,0,19);menu.Padding=new(8,2,8,5);
        tile.Children.Add(menu);
        void Fit()
        {
            double width=body.ActualWidth;
            if(width<=0)return;
            int columns=Math.Clamp((int)((width+22)/290),1,5);
            layout.Width=Math.Clamp(Math.Floor(width/columns)-13,224,415);
            poster.Height=Math.Round(layout.Width*9/16);
        }
        void Resize(object sender,SizeChangedEventArgs e)=>Fit();
        tile.Loaded+=(_,_)=>{body.SizeChanged+=Resize;Fit();};
        tile.Unloaded+=(_,_)=>body.SizeChanged-=Resize;
        return tile;
    }
    static Border WatchLine(double fraction)
    {
        var line=new Grid{Height=4,Background=B("#625C6168")};
        fraction=Math.Clamp(fraction,0,1);
        line.ColumnDefinitions.Add(new(){Width=new(fraction,GridUnitType.Star)});
        line.ColumnDefinitions.Add(new(){Width=new(1-fraction,GridUnitType.Star)});
        line.Children.Add(new Border{Background=B(mint),CornerRadius=new(2)});
        return new Border{Child=line,Margin=new(8,6,12,3)};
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
    static Border MediaRow(UIElement content)=>new(){Child=content,BorderBrush=B("#303238"),BorderThickness=new(0,0,0,1),
        Margin=new(8,0,8,0),Padding=new(0,11,0,11)};
    string EpisodeLabel(Asset f)
    {
        if(f.Name.Episode<=0||f.Name.Part!=""||f.Name.End>f.Name.Episode)return f.Name.Slot;
        return (f.Name.Season>0?L("الموسم ","Season ")+f.Name.Season+"  ·  ":"")+L("الحلقة ","Episode ")+f.Name.Episode;
    }
}
