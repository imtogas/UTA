using UTA.Library;

namespace UTA.Tests;

public static class MediaPolishTests
{
    [Test]
    public static void Episode_frame_is_independent_of_plot_spoilers()
    {
        var path=Environment.GetEnvironmentVariable("UTA_EPISODE_SAMPLE");
        if(string.IsNullOrWhiteSpace(path))Assert.Skip("Requires a local episode");
        TestFfmpeg.Load();
        var image=Hub.ReadPreview(path!,1400);
        Assert.True(image is {IsFrozen:true,PixelWidth:320},"Decoded a usable thumbnail");
        using var db=new Catalog(Path.Combine(Path.GetTempPath(),"episode-visibility"));
        var options=db.Options;
        Assert.True(options.HideSpoilers&&!options.HideEpisodeImages,"Show images while keeping plot hidden");
        options.HideEpisodeImages=true;
        db.Put("main",options);
        Assert.True(db.Options.HideEpisodeImages,"Persist explicit opt out");
    }

    [Test]
    public static void Picture_settings_are_isolated_and_persist()
    {
        using var db=new Catalog(Path.Combine(Path.GetTempPath(),"title-settings"));
        var a=Episode(1);
        QueuePlan Plan()=>new(db,db.For(a.Show),new Matcher([]),new(){{a.Path,a}},90);
        var defaults=new UTA.Player.Picture{Brightness=5,Custom=["base"]};
        db.Put(a.Show,new Work{Favorite=true});
        var p=Plan().ResolvePicture(defaults);
        p.Brightness=20;p.Custom[0]="other";p.Preset=p.NextAnimeQuality();
        Plan().StorePicture(p);
        Assert.True(db.For(a.Show).Favorite,"Retain corrections");
        Assert.Equal(20,Plan().ResolvePicture(defaults).Brightness);
        Assert.Equal("Anime4K Performance",Plan().ResolvePicture(defaults).Preset);
        Assert.True(defaults.Brightness==5 && defaults.Custom[0]=="base","Independent picture");
        for(int i=0;i<4;i++)p.Preset=p.NextAnimeQuality();
        Assert.Equal("Original",p.Preset);
        Plan().StorePicture(null);
        Assert.Equal(5,Plan().ResolvePicture(defaults).Brightness);
    }

    [Test]
    public static void Home_layout_is_complete_and_preserves_order()
    {
        Assert.Equal("later,quick,capture,continue,new",string.Join(",",Hub.OrderHome(["later","quick","gone","later"])));
    }

    [Test]
    public static void Missing_excludes_unreleased_episodes_and_extras()
    {
        var today=DateOnly.FromDateTime(DateTime.Now);
        var meta=new Meta("","","","","","","Running",0,1,4,"","","",[],
            [new(1,4,"",0,"",""){AirDate=today.AddDays(7)},new(1,2,"",0,"",""){AirDate=today.AddDays(-1)}]);
        Assert.Equal("1   S01E02",Hub.Missing([Episode(1),Episode(3),Episode(3),Episode(2,"Extra")],meta));
        Assert.Equal(4,meta.Next(today)!.Number);
    }

    [Test]
    public static void Artwork_tint_prefers_color_and_ignores_greys()
    {
        static System.Windows.Media.Color? Sample(byte red,byte blue)
        {
            var data=new byte[32*32*4];
            for(int i=0;i<data.Length;i+=4){data[i]=blue;data[i+1]=60;data[i+2]=red;data[i+3]=255;}
            return Hub.ArtworkTone(System.Windows.Media.Imaging.BitmapSource.Create(32,32,96,96,
                System.Windows.Media.PixelFormats.Bgra32,null,data,128));
        }
        Assert.True(Sample(240,10) is {} warm && warm.R>warm.B,"Warm poster");
        Assert.True(Sample(10,240) is {} cold && cold.B>cold.R,"Cool poster");
        Assert.True(Sample(60,60)==null,"Neutral fallback");
    }

    [Test]
    public static void Manual_metadata_first_season_and_pinned_refresh()
    {
        foreach(var q in new[]{"Haikyuu Season 1","Haikyuu 1st Season","Haikyuu S01"})
            Assert.True(Metadata.ManualQuery(q,"Kitsu")=="Haikyuu","First season is the base title");
        foreach(var q in new[]{"86","Example Season 2","Example Part 2","Season 1"})
            Assert.True(Metadata.ManualQuery(q,"Kitsu")==q,"Keep identifying numbers");
        var root=Path.Combine(Path.GetTempPath(),"manual-match");
        var key=Episode(1).Show;
        using(var db=new Catalog(root)){
            db.Put(key,new Work{Pinned=new("Kitsu",8133,"Haikyuu!!","2014",""){Count=25},Favorite=true});
            Metadata.Refresh(db,[key]);
        }
        using var reopened=new Catalog(root);
        Assert.True(reopened.For(key) is {Favorite:true,Pinned:{Provider:"Kitsu",Id:8133,Count:25}},"Keep selected ID on refresh");
    }

    static Asset Episode(int number,string part="")=>new($"test-{number}.mkv","","anime",1,1,default,
        new MediaName("Example",2026,1,number,number,part,"","",""));

    [Test]
    public static void Resume_skips_finished_versions_extras_and_hidden_titles()
    {
        var first=Episode(1);var other=first with{Path="alternate.mkv"};
        var second=Episode(2);var extra=Episode(3,"Extra");
        Asset[] items=[first,other,second,extra];
        Dictionary<string,Viewed> views=[];
        Asset? Target()=>Hub.ResumeTarget(items,x=>views.GetValueOrDefault(x.Path));
        Assert.True(Target()==null,"No activity");
        views[first.Path]=new(55,100,false,DateTime.UtcNow);
        Assert.Equal(first,Target());
        views[other.Path]=new(99,100,true,DateTime.UtcNow);
        Assert.Equal(second,Target());
        views[second.Path]=new(12,100,false,DateTime.UtcNow,true);
        Assert.True(Target()==null,"No hidden or extra episode");
        views[second.Path]=new(100,100,true,DateTime.UtcNow);
        Assert.True(Target()==null,"All complete");
    }

    [Test]
    public static void Series_tracks_survive_reordering_and_ambiguous_matches_fall_back()
    {
        var folder=Path.Combine(Path.GetTempPath(),"preference");
        using(var db=new Catalog(folder))db.Put("series|test|sid",new SeriesTrack("ar","Full",false));
        using var reopened=new Catalog(folder);
        var pref=reopened.Get<SeriesTrack>("series|test|sid")!;
        Assert.Equal("4",pref.Resolve([("1",new("eng","Full",false)),("4",new("ara","Full",false))]));
        Assert.True(pref.Resolve([("1",new("ara","A",false)),("2",new("ar","B",false))])==null,"Ambiguous");
        Assert.True(pref.Resolve([("1",new("ara","Full",true))])==null,"External differs");
        var unlabeled=new SeriesTrack("","",false,Layout:"aac|aac",Position:1);
        Assert.Equal("7",unlabeled.Resolve([("7",unlabeled)]));
        Assert.True(unlabeled.Resolve([("7",unlabeled with{Layout="aac|opus"})])==null,"Layout changed");
        Assert.Equal("no",(pref with{Off=true}).Resolve([]));
        Assert.True(reopened.Get<SeriesTrack>("series|other|sid")==null,"Separate titles");
    }

    [Test]
    public static void Missing_poster_refresh_respects_custom_art_and_preferences()
    {
        var root=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),"posters")).FullName;
        using var db=new Catalog(root);
        var a=Episode(1) with{Path=Path.Combine(root,"example.mkv")};
        var w=new Work{Favorite=true,Poster=Path.Combine(root,"custom.jpg")};
        Assert.True(Metadata.MissingPoster(db,w,a),"Missing");
        File.WriteAllBytes(w.Poster,[1,2]);
        Assert.True(!Metadata.MissingPoster(db,w,a),"Custom poster preserved");
        db.Put(a.Show,w);
        Metadata.Refresh(db,[a.Show],true);
        Assert.True(db.For(a.Show) is {Favorite:true,PosterOnly:true,RefreshRequested:true},"Artwork request");
        Metadata.Refresh(db,[a.Show]);
        Assert.True(!db.For(a.Show).PosterOnly,"Full refresh still available");
    }
}
