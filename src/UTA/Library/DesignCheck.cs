#if PLAYER_CHECK
namespace UTA.Library;
internal sealed partial class Hub
{
    internal async Task CheckArtwork(Action<bool,string> ok)
    {
        GameMode.Fixture=true;
        Metadata.Token="";
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(35));
        const string root=@"D:\Sample";
        string path=Path.Combine(root,"[QA] Cowboy Bebop - S01E01.mkv");
        db.Put("main",new Options{Roots=[new(root,"auto","Example")]});
        db.Put(path,new Asset(path,root,"series",1,1,DateTime.UtcNow,MediaName.Parse(path,"anime")));
        await Metadata.Next(db,stop.Token);
        var title=db.For(db.Recognized().Single().Show);
        ok(title.Data!=null && title.Pinned?.Provider=="Kitsu","Kitsu match "+title.Issue);
        if(title.Data is {} m)
        {
            var art=Metadata.ArtPath(db,m.Poster);
            ok(File.Exists(art) && await Task.Run(()=>DecodeArt(art,300))!=null,"cached poster decodes");
            ok(!await Metadata.Next(db,stop.Token),"no repeated lookup");
        }
    }
    internal void DesignCheck(string dir,Action<bool,string> ok)
    {
        dir=Directory.CreateDirectory(Path.Combine(dir,"design")).FullName;
        string root=@"D:\Media\Sample library";
        db.Put("main",new Options{Roots=[new(root,"auto","Media")]});
        void Shot(string name)
        {
            UpdateLayout();
            Dispatcher.Invoke(()=>{},System.Windows.Threading.DispatcherPriority.ContextIdle);
            QAView(Path.Combine(dir,name+".png"));
            ok(body.ActualWidth>140&&scroll.ViewportHeight>100,name);
        }
        if(arabic())Owner.Section("lang");
        var saved=db.Options;
        foreach(string k in new[]{"movies","anime"})
        {
            Open(k);
            string sample=Path.Combine(db.Folder,k);
            AddRoot(sample,k);
            ok(page==k&&db.Options.Roots.Any(r=>r.Path==sample&&r.Kind==k),"add folder stays in "+k);
        }
        db.Put("main",saved);
        Open("movies");Shot("empty");
        string[] files=["[Studio] Moonlight - 01.mkv","[Studio] Moonlight - 02.mkv","Ocean View.2024.2160p.mkv","Pines.S01E02.mkv","Summer.2019.1080p.mkv"];
        foreach(string file in files)
        {
            var path=Path.Combine(root,file);
            db.Put(path,new Asset(path,root,"auto",1,2,DateTime.UtcNow,MediaName.Parse(path,"auto"),1470,1080));
            if(file==files[0])viewing.Log(path,420,1470,false);
        }
        foreach(string tab in new[]{"home","library","anime","movies","series","favorites","history"}){Open(tab);Shot(tab);}
        Open("anime");ShowTitle(shows.Values.First(x=>x[0].Kind=="anime")[0].Show);Shot("details");
        var before=rail.Children[0];
        Open("sources");
        ok(ReferenceEquals(before,rail.Children[0]),"workspace navigation retains rail");
        for(settingsGroup=0;settingsGroup<7;settingsGroup++){Render();Shot("settings-"+settingsGroup);}
        settingsGroup=2;Owner.Section("lang");collapsed=true;Owner.Width=890;Open("sources");Shot("folders-ar");
        Open("library");Shot("library-ar");
        Open("history");Shot("history-ar");
        Open("anime");ShowTitle(shows.Values.First(x=>x[0].Kind=="anime")[0].Show);Shot("details-ar");
        settingsGroup=4;playerSettingsTab=1;Owner.Width=770;Open("sources");Shot("quality-ar");
        Owner.Width=1920;Owner.Height=1080;Open("home");Shot("home-ar");
        Owner.Width=2560;Owner.Height=1440;Open("movies");Shot("movies-ar-wide");
    }
}
#endif
