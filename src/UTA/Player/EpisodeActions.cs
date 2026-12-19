using System.Windows;

namespace UTA.Player;

public partial class PlayerWindow
{
    bool cancelNext;
    (bool skip,bool advance,int part,int seconds,bool arabic)? lastPrompt;
    void SetAutoNext(bool enabled)
    {
        prefs.Next=enabled;
        cancelNext=false;
        engine?.Set("keep-open",enabled?"no":"always");
    }
    void ResetEpisodeChoice()
    {
        if(cancelNext)engine?.Set("keep-open",prefs.Next?"no":"always");
        cancelNext=false;
        lastPrompt=null;
    }

    static int ChapterKind(Track[] chapters,int index)
    {
        if(index<0||index>=chapters.Length)return 0;
        return chapters[index].Title.Trim().ToLowerInvariant() switch
        {
            "intro" or "opening" or "opening credits" or "op" or "المقدمة" or "شارة البداية"=>1,
            "ending" or "end credits" or "credits" or "ed" or "شارة النهاية"=>2,
            _=>0
        };
    }

    void ShowEpisodeActions(Playback s)
    {
        if(mini||s.Path==""||details==null||dragging)
        {
            EpisodeActions.Visibility=Visibility.Collapsed;
            return;
        }
        bool next=s.Index>=0&&s.Index+1<details.Paths.Length;
        int part=ChapterKind(details.Chapters,s.Chapter);
        bool skip=part!=0&&s.Chapter+1<details.Chapters.Length;
        double left=(s.Duration-s.Time)/Math.Max(.01,s.Speed);
        bool count=next&&prefs.Next&&!cancelNext&&left is >0 and <=10;
        bool advance=next&&(count||part==2&&!skip&&!cancelNext);
        EpisodeActions.Visibility=skip||advance?Visibility.Visible:Visibility.Collapsed;
        if(!skip&&!advance)return;
        int seconds=count?(int)Math.Ceiling(left):0;
        var prompt=(skip,advance,part,seconds,prefs.Arabic);
        if(lastPrompt==prompt)return;
        lastPrompt=prompt;
        EpisodeActions.FlowDirection=prefs.Arabic?FlowDirection.RightToLeft:FlowDirection.LeftToRight;
        SkipPart.Visibility=skip?Visibility.Visible:Visibility.Collapsed;
        if(skip)SkipPart.Content=part==1?L("تخطّي المقدمة","Skip intro"):L("تخطّي النهاية","Skip credits");
        PlayFollowing.Visibility=advance?Visibility.Visible:Visibility.Collapsed;
        CancelFollowing.Visibility=count?Visibility.Visible:Visibility.Collapsed;
        PlayFollowing.Content=count?L($"التالي خلال {seconds} ث",$"Next in {seconds}s"):L("تشغيل التالي","Play next");
        CancelFollowing.Content=L("إلغاء","Cancel");
    }

    void SkipChapter(object sender,RoutedEventArgs e)
    {
        if(state is { } s&&details!=null&&ChapterKind(details.Chapters,s.Chapter)!=0&&s.Chapter+1<details.Chapters.Length)
            engine?.Set("chapter",(s.Chapter+1).ToString());
    }
    void PlayFollowingNow(object sender,RoutedEventArgs e)=>Step(1);
    void CancelOnce(object sender,RoutedEventArgs e)
    {
        cancelNext=true;
        engine?.Set("keep-open","always");
        EpisodeActions.Visibility=Visibility.Collapsed;
    }
}
