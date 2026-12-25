namespace UTA.Player;

// Keep decoder diagnostics, but avoid a burst of popups when playback has already
// restarted after a seek. Never intercept playback errors or unrelated messages.
internal sealed class SeekDiagnostics
{
    long seekAt=-10000,first;
    string message="";
    bool restarted;
    double? clock;
    public int Count{get;private set;}
    public bool Pending=>Count>0;
    public void Seek(long now){seekAt=now;restarted=false;clock=null;}
    public void Restart()=>restarted=true;
    public bool Defer(string line,long now)
    {
        if(now-seekAt>1400)return false;
        if(!(line.StartsWith("hevc: Could not find ref with POC ",StringComparison.Ordinal)||
             line.StartsWith("hevc: Error constructing the frame RPS",StringComparison.Ordinal)||
             line.StartsWith("av1: No sequence header available",StringComparison.Ordinal)||
             line.StartsWith("av1: Missing Sequence Header",StringComparison.Ordinal)||
             line.StartsWith("av1: Failed to read packet",StringComparison.Ordinal)||
             line.StartsWith("av1: Failed to read unit ",StringComparison.Ordinal)))return false;
        if(Count++==0){first=now;message=line;}
        return true;
    }
    public (int Count,string Message,bool Recovered)? Poll(long now,bool videoReady,double position)
    {
        if(!Pending)return null;
        bool recovered=false;
        if(restarted&&videoReady&&double.IsFinite(position)){
            clock??=position;
            recovered=position-clock.Value>=.20;
        }
        if(!recovered&&now-first<2500)return null;
        int count=Count;Count=0;clock=null;
        return (count,message,recovered);
    }
}
