using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UTA.Ui;

namespace UTA.Library;

internal sealed partial class Hub
{
    Grid ResumeCard(Asset[] title,Asset file,Border poster)
    {
        poster.Width=92;poster.Height=138;poster.Margin=new(0,0,9,0);
        var layout=new DockPanel{Width=364};
        layout.Children.Add(poster);
        var copy=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        var heading=T(TitleOf(title),17,"#F5F8FC",true);
        heading.MaxHeight=46;heading.TextTrimming=TextTrimming.CharacterEllipsis;
        heading.Margin=new(8,0,38,4);
        copy.Children.Add(heading);
        copy.Children.Add(T(file.Name.Episode>0?EpisodeLabel(file):Label(file.Kind),14,muted));
        var view=View(file);
        if(view is {Duration:>0,Seconds:>0})
        {
            double fraction=Math.Clamp(view.Seconds/view.Duration,0,1);
            int minutes=(int)Math.Ceiling(Math.Max(0,view.Duration-view.Seconds)/60);
            copy.Children.Add(WatchLine(fraction));
            copy.Children.Add(T($"{Math.Floor(fraction*100)}%   ·   "+L($"متبقي {minutes} د",$"{minutes} min left"),12,muted));
        }
        var caption=new StackPanel{Orientation=Orientation.Horizontal,Margin=new(8,7,0,0)};
        caption.Children.Add(new PhIcon{Kind="play",Size=17,Foreground=B(mint),VerticalAlignment=VerticalAlignment.Center});
        caption.Children.Add(T(view?.Seconds>0?L("أكمل المشاهدة","Continue watching"):L("شغّل الحلقة التالية","Play next episode"),14,mint,true));
        copy.Children.Add(caption);layout.Children.Add(copy);
        var tile=new Grid{Margin=new(4,6,10,8)};
        var start=Btn(layout,()=>Play(title,file,true));start.Margin=new(0);start.Padding=new(12);
        start.ToolTip=TitleOf(title);
        tile.Children.Add(start);
        var menu=AttachTitleMenu(tile,title,true);
        menu.HorizontalAlignment=HorizontalAlignment.Right;menu.VerticalAlignment=VerticalAlignment.Top;
        menu.Margin=new(9);menu.Padding=new(7,2,7,5);
        tile.Children.Add(menu);
        return tile;
    }
    static Border WatchLine(double fraction)
    {
        var line=new Grid{Height=4,Background=B("#2B3846")};
        fraction=Math.Clamp(fraction,0,1);
        line.ColumnDefinitions.Add(new(){Width=new(fraction,GridUnitType.Star)});
        line.ColumnDefinitions.Add(new(){Width=new(1-fraction,GridUnitType.Star)});
        line.Children.Add(new Border{Background=B(mint),CornerRadius=new(2)});
        return new Border{Child=line,Margin=new(8,6,12,3)};
    }
    static Button IconAction(string kind,string text,Action action,bool accent=false)
    {
        var content=new StackPanel{Orientation=Orientation.Horizontal};
        content.Children.Add(new PhIcon{Kind=kind,Size=18,VerticalAlignment=VerticalAlignment.Center});
        content.Children.Add(new TextBlock{Text=text,Margin=new(9,0,0,0),FontWeight=FontWeights.SemiBold});
        return Btn(content,action,accent);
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
    static Border MediaRow(UIElement content)=>new(){Child=content,BorderBrush=B("#293442"),BorderThickness=new(0,0,0,1),
        Margin=new(8,0,8,0),Padding=new(0,14,0,14)};
    string EpisodeLabel(Asset f)
    {
        if(f.Name.Episode<=0||f.Name.Part!=""||f.Name.End>f.Name.Episode)return f.Name.Slot;
        return (f.Name.Season>0?L("الموسم ","Season ")+f.Name.Season+"  ·  ":"")+L("الحلقة ","Episode ")+f.Name.Episode;
    }
}
