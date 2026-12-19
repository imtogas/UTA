using UTA.Library;
namespace UTA.Tests;

public static class MixedLibraryTests
{
    [Test]
    public static void Unchanged_folder_recovers_missing_movies_and_preserves_progress()
    {
        var folder=Path.Combine(Path.GetTempPath(),"missing-film");
        var root=Directory.CreateDirectory(Path.Combine(folder,"mixed")).FullName;
        var child=Directory.CreateDirectory(Path.Combine(root,"movie")).FullName;
        var film=Path.Combine(child,"Example Fiction (1994) (1080p BluRay x265 SDR DDP 5 1 English - Group).mkv");
        File.WriteAllBytes(film,[1]);
        using var db=new Catalog(folder);
        db.Put("main",new Options{Roots=[new(root,"auto","Mixed")],PauseWhileGaming=false});
        db.Put(child,Directory.GetLastWriteTimeUtc(child).Ticks);
        db.Put(film,new Viewed(12,100,false,DateTime.UtcNow));
        using var index=new LibraryIndex(db,()=>{});
        void Scan()=>index.Scan([root],default).GetAwaiter().GetResult();
        Scan();
        Thread.Sleep(1900);
        Scan();
        var item=db.Recognized().Single();
        Assert.Equal("movies",item.Kind);
        Assert.Equal("Example Fiction",item.Name.Title);
        Assert.Equal(1994,item.Name.Year);
        Assert.Equal(12d,db.Get<Viewed>(film)!.Seconds);
        var second=Path.Combine(child,"Another Movie (2002).mp4");
        File.WriteAllBytes(second,[2]);
        db.Put(child,Directory.GetLastWriteTimeUtc(child).Ticks);
        index.Rescan(root);
        Scan();
        Thread.Sleep(1900);
        Scan();
        Assert.Equal(2,db.Recognized().Length);
        Assert.Equal(item.Added,db.Get<Asset>(film)!.Added);
    }

    [Test]
    public static void Mixed_folder_classifies_per_title_and_keeps_user_decisions()
    {
        var folder=Path.Combine(Path.GetTempPath(),"mixed");
        string root=Path.Combine(folder,"anime");
        string[] files=["Modern Family S01E01 Pilot (1080p x265 10bit Joy).mkv","It.Ends.With.Us.2024.2160p.WEB-DL.H.265.mkv",
            "[Judas] Cowboy Bebop - S01E01.mkv","[Reaktor] Akira - 30th Anniversary [1080p][x265].mkv",
            "[Group] Example - 1101.mkv","[Group] Example - 1102.mkv","Desktop_2024.02.01.mp4","unidentified.mp4"];
        string[] kinds=["series","movies","anime","anime","anime","anime","local","unmatched"];
        using(var db=new Catalog(folder))
        {
            db.Put("main",new Options{Roots=[new(root,"anime","Mixed")]});
            foreach(string file in files)
            {
                string path=Path.Combine(root,file);
                db.Put(path,new Asset(path,root,"anime",1,1,DateTime.UtcNow,MediaName.Parse(path,"anime")));
            }
            var a=db.All<Asset>()[Path.Combine(root,files[0])];
            db.Put(a.Show,new Work{Favorite=true,Links={{a.Path,"ar.ass"}}});
            db.Put(a.Path,new Viewed(23,100,false,DateTime.UtcNow));
            foreach(var hint in new[]{"anime","auto"})
            {
                db.Put("main",new Options{Roots=[new(root,hint,"Mixed")]});
                var all=db.Recognized().ToDictionary(x=>Path.GetFileName(x.Path));
                for(int i=0;i<files.Length;i++)Assert.Equal(kinds[i],all[files[i]].Kind,files[i]);
                Assert.Equal(all[files[4]].Show,all[files[5]].Show);
                var w=db.For(all[files[0]].Show);
                Assert.True(w.Favorite && w.Links[a.Path]=="ar.ass","preserved links");
            }
            Assert.True(File.Exists(Path.Combine(db.Folder,"before-regroup-171.db")),"backup before regrouping");
            db.Put(a.Path,new Revision(Kind:"local"));
        }
        using var reopened=new Catalog(folder);
        var first=reopened.Recognized().Single(x=>x.Path.EndsWith(files[0]));
        Assert.Equal("local",first.Kind);
        Assert.Equal(23d,reopened.Get<Viewed>(first.Path)!.Seconds);
        Assert.Equal("Aldnoah.Zero",MediaName.Display("Aldnoah.Zero (2014) [Group]"));
        Assert.Equal("Aldnoah.Zero",MediaName.Display("Aldnoah.Zero (2014) [1080p x265 HEVC 10bit BluRay Dual Audio AAC]"));
    }
}
