using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UTA.Ui;

namespace UTA.Library;

internal sealed partial class Hub
{
    void GenesisBanner(Asset[]? title)
    {
        var art=new ImageBrush(Genesis.Stage){Stretch=Stretch.UniformToFill,AlignmentY=AlignmentY.Top,AlignmentX=AlignmentX.Center};
        var hero=new Border{CornerRadius=new(16),BorderThickness=new(1),BorderBrush=Glass.Edge,Background=art,Margin=new(7,5,7,14),FlowDirection=FlowDirection.LeftToRight};
        var shade=new LinearGradientBrush{StartPoint=new(0,0),EndPoint=new(1,0)};
        shade.GradientStops.Add(new(Color.FromArgb(225,14,8,18),0));
        shade.GradientStops.Add(new(Color.FromArgb(148,14,8,18),.39));
        shade.GradientStops.Add(new(Colors.Transparent,.71));
        var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left,
            Margin=new(26,20,12,20),FlowDirection=arabic()?FlowDirection.RightToLeft:FlowDirection.LeftToRight};
        hero.Child=new Border{CornerRadius=new(16),Background=shade,Child=text};
        text.Children.Add(T("U T A    /    NEW GENESIS",12,"#FF90AB",true));
        var heading=T(title==null?"New Genesis":TitleOf(title),32,"#FFFFFF",true);
        heading.TextTrimming=TextTrimming.CharacterEllipsis;
        heading.MaxHeight=92;
        text.Children.Add(heading);
        var current=title==null?null:ResumeTarget(title,View);
        var file=current??title?.FirstOrDefault();
        string facts="Every moment has a rhythm.";
        if(file!=null && title!=null)
        {
            var year=For(title).Data?.Year;
            if(string.IsNullOrEmpty(year)&&file.Name.Year>0)year=file.Name.Year.ToString();
            facts=string.Join("   ·   ",new[]{Label(file.Kind),year,file.Name.Episode>0?file.Name.Slot:null}.Where(x=>!string.IsNullOrEmpty(x)));
        }
        var caption=T(facts,14,"#E7DDEA");
        if(title==null)caption.FlowDirection=FlowDirection.LeftToRight;
        text.Children.Add(caption);
        Button? compactStart=null;
        if(title!=null){
            var actions=new WrapPanel{Margin=new(0,10,0,0)};
            var start=IconAction("play",current!=null?L("استئناف","Resume"):L("تشغيل","Play"),()=>Play(title,null),true);
            start.Padding=new(19,10,19,10);
            compactStart=start;
            actions.Children.Add(start);
            var w=For(title);
            var heart=Btn(new PhIcon{Kind="heart",Size=20,Foreground=B(w.Favorite?mint:"#FFFFFF")},()=>{w.Favorite=!w.Favorite;Save(title);});
            heart.Padding=new(10);
            heart.ToolTip=w.Favorite?L("إزالة من المفضلة","Remove from favorites"):L("إضافة للمفضلة","Add to favorites");
            actions.Children.Add(heart);
            var details=Btn(L("التفاصيل","Details"),()=>ShowTitle(title[0].Show));
            details.MinHeight=40;
            actions.Children.Add(details);
            text.Children.Add(actions);
        }
        hero.SizeChanged+=(_,_)=>{
            var width=hero.ActualWidth;
            hero.MinHeight=Math.Clamp(width*.29,205,440);
            shade.GradientStops[1].Offset=width<690?.49:.39;
            text.MaxWidth=Math.Clamp(width*.46,title==null?190:252,650);
            if(compactStart!=null)compactStart.Padding=width<600?new(12,10,12,10):new(19,10,19,10);
            heading.FontSize=width<710?23:width>1100?40:32;
            heading.MaxHeight=heading.FontSize*2.6;
        };
        body.Children.Add(hero);
    }
}
