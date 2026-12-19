using UTA.Library;

namespace UTA.Tests;

public static class MediaPolishTests
{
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
