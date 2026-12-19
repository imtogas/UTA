using UTA.Library;

namespace UTA.Player;

public partial class PlayerWindow
{
    sealed record Visit(Hub.Page? Page,string Panel,string? File,string Category);
    readonly List<Visit> past=[],future=[];
    Visit Here()=>hub?.IsVisible==true
        ? new(hub.Snapshot(),"",null,"")
        : new(null,pane=="about"?"about":"player",state?.Path,category);

    static void Push(List<Visit> stack,Visit item)
    {
        if(stack.Count>0 && stack[^1]==item)return;
        if(stack.Count>=64)stack.RemoveAt(0);
        stack.Add(item);
    }
    internal void Remember()
    {
        if(restoring || returning)return;
        Push(past,Here());future.Clear();
    }
    bool restoring;
    void Browse(bool forward)
    {
        if(returning||changingTray||ending||restoring||dragging)return;
        var source=forward?future:past;
        var here=Here();
        while(source.Count>0)
        {
            var target=source[^1];source.RemoveAt(source.Count-1);
            if(target==here || target.File is {Length:>0} file && !File.Exists(file))continue;
            Push(forward?past:future,here);
            if(engine!=null || full || mini)Navigate("history",target);
            else RestoreVisit(target);
            return;
        }
        if(!forward && hub?.IsVisible!=true)Navigate("back");
    }
    void RestoreVisit(Visit target)
    {
        restoring=true;
        try
        {
            HideSide();
            if(target.Page!=null)EnsureHub().Restore(target.Page);
            else if(target.File is {Length:>0} path)
            {
                var view=EnsureHub();
                if(!view.Replay(path))Play(new([path],target.Category));
            }
            else Section(target.Panel);
        }
        catch(Exception ex){Error(ex.Message);}
        finally{restoring=false;}
    }
}
