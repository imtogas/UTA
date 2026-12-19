#if PLAYER_CHECK
using System.Diagnostics;
namespace UTA.Player;
public partial class PlayerWindow
{
    async void CheckCadence()
    {
        var log=Path.Combine(AppContext.BaseDirectory,"..","qa","player","cadence.log");
        var path=Environment.GetEnvironmentVariable("UTA_LOCAL_TEST")!;
        bool anime=Environment.GetEnvironmentVariable("UTA_TEST_ANIME")=="1";
        prefs.Mute=true;
        prefs.Pictures["general"]=anime?new Picture{Preset="Anime4K Ultra"}:
            new Picture{Preset="Cinema",Scale="ewa_lanczossharp",Sharpness=.12,Deband=true};
        Width=1920;Height=1080;UpdateLayout();
        var sw=Stopwatch.StartNew();
        File.WriteAllText(log,"ms pos video audio cache buffering drops avsync hwdec output fps\n");
        try{
            Play(new([path]));
            double last=-1;long since=0,max=0;int samples=0;
            while(sw.ElapsedMilliseconds<20500)
            {
                await Task.Delay(160);
                if(engine==null)continue;
                var signal=new TaskCompletionSource<(double,string)>(TaskCreationOptions.RunContinuationsAsynchronously);
                engine.Send(m=>{
                    string[] keys=["video-pts","audio-pts","demuxer-cache-duration","paused-for-cache","frame-drop-count","avsync","hwdec-current","ao","container-fps"];
                    signal.TrySetResult((m.Number("time-pos"),string.Join(" ",keys.Select(k=>m.Get(k)))));
                });
                var (pos,line)=await signal.Task.WaitAsync(TimeSpan.FromSeconds(4));
                long at=sw.ElapsedMilliseconds;
                File.AppendAllText(log,$"{at} {pos} {line}\n");
                if(pos<=0)continue;
                samples++;
                if(last>=0)max=Math.Max(max,at-since);
                if(pos!=last){last=pos;since=at;}
                if(pos>=14)break;
            }
            File.AppendAllText(log,$"samples={samples} maxGap={max} mediaSeconds={last}\n");
        }catch(Exception e){File.AppendAllText(log,e.GetType().Name);}
        finally{CloseWorkspaceOnly();}
    }
}
#endif
