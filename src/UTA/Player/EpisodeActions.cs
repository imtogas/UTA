using System.Windows;

namespace UTA.Player;

public partial class PlayerWindow
{
    string? previewPath;
    int previewRequest;
    async void ShowNextCard(string path,Library.QueuePlan? plan)
    {
        if(previewPath==path)return;
        previewPath=path;
        int request=++previewRequest;
        Ui.Glass.Style(NextCard,13);
        NextArt.Background=System.Windows.Media.Brushes.Transparent;
        NextPlaceholder.Visibility=Visibility.Visible;
        NextTitle.Text=Path.GetFileNameWithoutExtension(path);
        NextNumber.Text=L("التالي","Up next");
        if(plan==null||!plan.Files.TryGetValue(path,out var file))return;
        NextTitle.Text=plan.Work.Title!=""?plan.Work.Title:plan.Work.Data?.Title??Library.MediaName.Display(file.Name.Title);
        if(file.Name.Episode>0)NextNumber.Text=file.Name.Slot;
        if(hub==null)return;
        try
        {
            var image=await hub.NextArtwork(plan,file);
            if(image==null||ending||request!=previewRequest)return;
            NextArt.Background=new System.Windows.Media.ImageBrush(image){Stretch=System.Windows.Media.Stretch.UniformToFill,
                RelativeTransform=prefs.Arabic?new System.Windows.Media.ScaleTransform(-1,1,.5,.5):System.Windows.Media.Transform.Identity};
            NextPlaceholder.Visibility=Visibility.Collapsed;
        }
        catch(OperationCanceledException){}
        catch(Exception ex){AppLog.Write(folder,ex.Message);}
    }
    bool cancelNext;
    string? autoSkippedPath;
    int autoSkippedChapter=-1;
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
        autoSkippedPath=null;
        autoSkippedChapter=-1;
        lastPrompt=null;
        ++previewRequest;previewPath=null;
        NextCard.Visibility=Visibility.Collapsed;NextArt.Background=null;
    }

    internal static bool ShouldAutoSkipIntro(bool enabled,int chapterKind,int chapter,int chapterCount,string path,string? lastSkippedPath,int lastSkippedChapter)=>
        enabled&&chapterKind==1&&chapter>=0&&chapter+1<chapterCount&&
        !string.IsNullOrEmpty(path)&&!(string.Equals(path,lastSkippedPath,StringComparison.OrdinalIgnoreCase)&&chapter==lastSkippedChapter);

    internal static int ChapterKind(Track[] chapters,int index)
    {
        if(index<0||index>=chapters.Length)return 0;
        return chapters[index].Title.Trim().ToLowerInvariant() switch
        {
            "intro" or "opening" or "opening theme" or "opening credits" or "intro theme" or "op" or "op1" or "op2" or "المقدمة" or "شارة البداية" or "البداية"=>1,
            "ending" or "ending theme" or "end credits" or "credits" or "outro" or "ed" or "ed1" or "ed2" or "شارة النهاية" or "النهاية"=>2,
            _=>0
        };
    }

    void ShowEpisodeActions(Playback s)=>ShowEpisodeActions(s,details,currentPlan);

    internal void ShowEpisodeActions(Playback s,Details? details,Library.QueuePlan? plan)
    {
        if(mini||s.Path==""||details==null||dragging)
        {
            EpisodeActions.Visibility=Visibility.Collapsed;
            return;
        }
        bool next=s.Index>=0&&s.Index+1<details.Paths.Length;
        int part=ChapterKind(details.Chapters,s.Chapter);
        bool skip=part!=0&&s.Chapter+1<details.Chapters.Length;
        if(ShouldAutoSkipIntro(prefs.AutoSkipIntro,part,s.Chapter,details.Chapters.Length,s.Path,autoSkippedPath,autoSkippedChapter))
        {
            autoSkippedPath=s.Path;
            autoSkippedChapter=s.Chapter;
            double returnTo=s.Time;
            engine?.Set("chapter",(s.Chapter+1).ToString());
            Note(L("تم تخطّي المقدمة","Skipped intro"),6000,L("تراجع","Undo"),()=>{JumpTo(returnTo);Notice.Visibility=Visibility.Collapsed;});
            EpisodeActions.Visibility=Visibility.Collapsed;
            return;
        }
        double left=(s.Duration-s.Time)/Math.Max(.01,s.Speed);
        bool count=next&&prefs.Next&&!cancelNext&&left is >0 and <=10;
        bool advance=next&&(count||part==2&&!skip&&!cancelNext);
        EpisodeActions.Visibility=skip||advance?Visibility.Visible:Visibility.Collapsed;
        if(!skip&&!advance)return;
        bool preview=advance&&Shell.ActualWidth>=(skip?850:640);
        NextCard.Visibility=preview?Visibility.Visible:Visibility.Collapsed;
        if(preview)ShowNextCard(details.Paths[s.Index+1],plan);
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
