using System.Windows.Interop;
using System.Windows.Threading;
using UTA.Player;
using UTA.Library;

namespace UTA.Tests;

public static class PlaybackHandoffTests
{
    [Test]
    public static void Silent_two_episode_handoff()
    {
        var root=Environment.GetEnvironmentVariable("UTA_PLAYER_FIXTURES");
        if(string.IsNullOrEmpty(root))Assert.Skip("Supply the local two-track sample.mkv and chapters.mkv fixtures");
        Exception? failure=null;
        var thread=new Thread(()=>{
            try{Run(root);}
            catch(Exception ex){failure=ex;}
        }){IsBackground=true};
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if(!thread.Join(25000))throw new TimeoutException("Player test timeout");
        if(failure!=null)throw failure;
    }

    static void Run(string root)
    {
        string folder=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"handoff")).FullName;
        using var db=new Catalog(folder);
        using var host=new HwndSource(new HwndSourceParameters("UTA QA",480,270){WindowStyle=0});
        var files=new[]{"sample.mkv","chapters.mkv"}.Select((name,i)=>{
            string path=Path.GetFullPath(Path.Combine(root,name));
            return new Asset(path,root,"series",File.GetLastWriteTimeUtc(path).Ticks,1,default,
                new MediaName("Test",2026,1,i+1,i+1,"","","",""));
        }).ToArray();
        var plan=new QueuePlan(db,new(),new Matcher([]),files.ToDictionary(x=>x.Path),90);
        Playback? state=null;
        var errors=new System.Collections.Concurrent.ConcurrentQueue<string>();
        var session=new PlayerSession(host.Handle,folder,true,s=>Volatile.Write(ref state,s),errors.Enqueue,()=>{});
        void Until(Func<bool> done,string label)
        {
            var start=Environment.TickCount64;
            while(!done())
            {
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Background,new Action(()=>{}));
                if(Environment.TickCount64-start>5500)throw new Exception(label+" "+state?.Index+" "+state?.Audio+" "+state?.Sub+" "+string.Join(" ",errors.Take(2)));
                Thread.Sleep(8);
            }
        }
        session.Start();
        try
        {
            session.Open(files.Select(x=>x.Path).ToArray(),false,plan);
            Until(()=>state is {Duration:>1,Time:>0},"first episode");
            session.Cmd("show-text","Volume 40%","850");
            session.TrackOption("aid","2");
            session.TrackOption("sid","no");
            Until(()=>state is {Audio:2,Sub:<1},"manual selection");
            Assert.True(db.Get<SeriesTrack>(files[0].Show+"|aid")!=null,"Audio preference stored");
            session.Cmd("seek",Mpv.F(state!.Duration-.45),"absolute+exact");
            Until(()=>state is {Index:1,Time:>0},"second episode");
            Until(()=>state is {Index:1,Time:>0,Audio:2,Sub:<1},"automatic next");
            Assert.True(db.Get<Viewed>(files[0].Path)?.Done==true,"Completion saved");
            Assert.True(errors.IsEmpty,string.Join(" ",errors.Take(2)));
        }
        finally
        {
            session.Stop();
            Until(()=>session.Worker!.IsCompleted,"shutdown");
        }
    }
}
