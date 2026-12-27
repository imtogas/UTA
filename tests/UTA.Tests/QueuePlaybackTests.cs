using UTA.Player;

namespace UTA.Tests;

public static class QueuePlaybackTests
{
    [Test]
    public static void Queue_click_changes_the_playing_file_and_resumes_after_pause()=>OnSta(()=>{
        var sample=Environment.GetEnvironmentVariable("UTA_EPISODE_SAMPLE");
        if(string.IsNullOrWhiteSpace(sample)||Environment.GetEnvironmentVariable("UTA_TEST_MPV")!="1")
            Assert.Skip("Requires the local MPV runtime and a synthetic video");
        string root=Folder();
        string[] files=[Path.Combine(root,"Episode 1.mkv"),Path.Combine(root,"Episode 2.mkv")];
        foreach(var path in files)File.Copy(sample!,path);
        using var host=new System.Windows.Forms.Panel{Width=640,Height=360};
        Playback? latest=null;
        var errors=new System.Collections.Concurrent.ConcurrentQueue<string>();
        var session=new PlayerSession(host.Handle,root,true,s=>Volatile.Write(ref latest,s),errors.Enqueue,()=>{});
        void Wait(Func<Playback,bool> ready,string message)
        {
            var until=Environment.TickCount64+7000;
            while(Environment.TickCount64<until)
            {
                System.Windows.Forms.Application.DoEvents();
                if(Volatile.Read(ref latest) is {} s&&ready(s))return;
                Thread.Sleep(15);
            }
            Assert.True(false,message+" "+string.Join(" ",errors));
        }
        session.Start();
        try
        {
            session.Open(files,false);
            Wait(s=>s.Index==0&&s.Time>0&&s.Muted,"Muted playback started");
            session.Set("pause","yes");
            session.Cmd("seek","3","absolute+exact");
            Wait(s=>s.Paused&&Math.Abs(s.Time-3)<.25,"Seek in first item");
            double originalAudio=Volatile.Read(ref latest)!.AudioDelay;
            foreach(double seconds in new[]{.5,.6,.7,.2,.1})
                session.TrackOption("sub-delay",Mpv.F(seconds));
            Wait(s=>Math.Abs(s.SubDelay-.1)<.0001&&s.AudioDelay==originalAudio,"Rapid subtitle changes reached MPV");
            PlayerWindow.PlayQueued(session,1);
            Wait(s=>s.Index==1&&s.Path==files[1]&&!s.Paused&&s.Time>0,"Second episode plays");
            Wait(s=>s.Index==1&&Math.Abs(s.SubDelay)<.0001,"Subtitle delay stays local to the first file");
            PlayerWindow.PlayQueued(session,0);
            Wait(s=>s.Index==0&&s.Path==files[0]&&!s.Paused&&s.Time>0,"First episode plays");
            Wait(s=>s.Index==0&&Math.Abs(s.SubDelay-.1)<.0001,"File-local subtitle delay restored");
        }
        finally
        {
            session.Stop();
            long deadline=Environment.TickCount64+5000;
            while(!session.Worker!.IsCompleted&&Environment.TickCount64<deadline)
            {
                System.Windows.Forms.Application.DoEvents();
                Thread.Sleep(15);
            }
            Assert.True(session.Worker.IsCompleted,"MPV released");
        }
    });
}
