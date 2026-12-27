using UTA.Library;
using UTA.Player;

namespace UTA.Tests;

public static class MediaPolishTests
{
    [Test]
    public static void Seek_position_uses_the_visible_track_with_thumb_insets()
    {
        Assert.Near(0,PlayerWindow.SeekFraction(-10,300),.0001);
        Assert.Near(.5,PlayerWindow.SeekFraction(150,300),.0001);
        Assert.Near(1,PlayerWindow.SeekFraction(294,300),.0001);
        Assert.Near(0,PlayerWindow.SeekFraction(2,8),.0001);
    }

    [Test]
    public static void Seek_hover_decodes_a_small_frame_from_local_media()
    {
        var path=Environment.GetEnvironmentVariable("UTA_EPISODE_SAMPLE");
        if(string.IsNullOrWhiteSpace(path))Assert.Skip("Requires a local episode");
        TestFfmpeg.Load();
        Assert.True(PlayerWindow.PreviewFrame(path!,3) is {IsFrozen:true,PixelWidth:224},"Seek preview width matches the picture");
        Assert.True(PlayerWindow.PreviewFrame("no-such-file",0)==null,"Time only on unavailable media");
    }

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

    [Test]
    public static void Late_metadata_response_cannot_restore_a_cleared_or_replaced_match()
    {
        using var db=new Catalog(Path.Combine(Path.GetTempPath(),"late-match"));
        var key=Episode(1).Show;
        var old=new MatchOption("Kitsu",123,"Example","2020","");
        var meta=new Meta("Example","","Story","2020","","","",24,1,12,"","","",[],[]);
        foreach(var replacement in new MatchOption?[]{null,old with{Id=124},old with{Provider="TVmaze"},old})
        {
            db.Put(key,new Work{Pinned=old,Favorite=true});
            var response=new TaskCompletionSource<Meta>(TaskCreationOptions.RunContinuationsAsynchronously);
            var refresh=Metadata.ApplyResponse(db,key,old,response.Task,default,refresh:true);
            if(replacement!=old){
                Metadata.Unpin(db,key);
                if(replacement!=null)db.Put(key,new Work{Pinned=replacement,Favorite=true});
            }
            response.SetResult(meta);
            refresh.GetAwaiter().GetResult();
            var after=db.For(key);
            Assert.Equal(replacement,after.Pinned);
            Assert.True(after.Favorite && (after.Data!=null)==(replacement==old),"Only the original current pin can refresh");
            if(replacement==null)Assert.True(after.RefreshRequested,"Keep automatic lookup queued");
        }
    }

    [Test]
    public static void Unpin_clears_pinned_match_and_preserves_user_preferences()
    {
        var root=Path.Combine(Path.GetTempPath(),"unpin-match");
        var key=Episode(1).Show;
        using(var db=new Catalog(root))
        {
            var meta=new Meta("Fetched","Original","Summary","2014","Action","","Finished",24,1,25,"https://kitsu.app/anime/8133","poster.jpg","backdrop.jpg",["alt.jpg"],[]);
            db.Put(key,new Work
            {
                Pinned=new("Kitsu",8133,"Haikyuu!!","2014",""){Count=25},
                Data=meta,
                Candidates=[new("Kitsu",8133,"Haikyuu!!","2014","")],
                PosterUrl="alt.jpg",
                Favorite=true,
                Later=true,
                Title="Custom",
                Poster="custom.jpg",
                Aliases=["Alt"],
                Links=new(){["ep1.mkv"]="ep1.ass"},
                Audio="jpn",
                Sub="ara",
                Intro=90,
                Ending=85,
                Offset=new(){[2]=12},
                Picture="Anime4K",
            });
            Metadata.Unpin(db,key);
        }
        using var reopened=new Catalog(root);
        var after=reopened.For(key);
        Assert.True(after.Pinned==null&&after.Data==null&&after.Candidates.Count==0&&after.PosterUrl==""&&after.RefreshRequested,"Cleared pinned match and queued refresh");
        Assert.True(after.Favorite&&after.Later&&after.Title=="Custom"&&after.Poster=="custom.jpg"&&after.Aliases.SequenceEqual(["Alt"])&&after.Links.GetValueOrDefault("ep1.mkv")=="ep1.ass","Preserved user preferences");
        Assert.True(after.Audio=="jpn"&&after.Sub=="ara"&&after.Intro==90&&after.Ending==85&&after.Offset.GetValueOrDefault(2)==12&&after.Picture=="Anime4K","Preserved playback settings");
    }

    [Test]
    public static void Edit_number_parsers_validate_seconds_and_offsets()
    {
        Assert.True(Hub.TryParseSeconds("", out int empty) && empty == 0, "Empty seconds defaults to 0");
        Assert.True(Hub.TryParseSeconds(" 90 ", out int secs) && secs == 90, "Valid seconds");
        Assert.True(Hub.TryParseSeconds("9999", out int clamped) && clamped == 3600, "Clamped max seconds");
        Assert.True(!Hub.TryParseSeconds("-5", out _), "Reject negative seconds");
        Assert.True(!Hub.TryParseSeconds("abc", out _), "Reject non-numeric seconds");

        Assert.True(Hub.TryParseOffsets("", out var emptyOffsets) && emptyOffsets.Count == 0, "Empty offsets");
        Assert.True(Hub.TryParseOffsets("1=0، 2=12, 3=100000", out var parsed)
            && parsed[1] == 0 && parsed[2] == 12 && parsed[3] == 99999, "Valid offsets with Arabic comma and clamp");
        Assert.True(!Hub.TryParseOffsets("0=10", out _), "Reject season 0");
        Assert.True(!Hub.TryParseOffsets("1=-3", out _), "Reject negative offset");
        Assert.True(!Hub.TryParseOffsets("1:12", out _), "Reject wrong separator");
        Assert.True(!Hub.TryParseOffsets("bad", out _), "Reject garbage offsets");
    }

    [Test]
    public static void Subtitle_size_shortcuts_accumulate_before_player_updates()
    {
        var size=new SubtitleSizeRequest();
        double Read(long ms)=>size.Current(1.0,null,ms);
        size.Request(PlayerPrefs.ClampSubtitleScale(Read(0)+.1),0);
        Assert.Equal(1.1,Read(1),"immediate pane redraw");
        size.Request(PlayerPrefs.ClampSubtitleScale(Read(10)+.1),10);
        size.Observe(1.1,false);
        Assert.Equal(1.2,Read(20),"old report must not swallow second press");
        size.Observe(1.2,false);
        Assert.Equal(1.5,size.Current(1.5,1.2,30),"later script override");
        size.Request(.9,40);
        size.Observe(1,true);
        Assert.Equal(1.0,Read(50),"file changed");
        size.Request(1.3,60);
        Assert.Equal(1.0,Read(1100),"unacknowledged request expires");
    }

    [Test]
    public static void Subtitle_ass_override_and_scale_helpers_normalize_and_clamp()
    {
        Assert.Equal("no", new PlayerPrefs { AssOverride = "unknown" }.NormalizedAssOverride(), "Invalid ASS mode falls back to no");
        Assert.Equal("yes", new PlayerPrefs { AssOverride = "yes" }.NormalizedAssOverride(), "Standard ASS mode");
        Assert.Equal("force", new PlayerPrefs { AssOverride = "force" }.NormalizedAssOverride(), "Force ASS mode");
        Assert.Equal("strip", new PlayerPrefs { AssOverride = "strip" }.NormalizedAssOverride(), "Strip ASS mode");
        Assert.Equal(0.5, PlayerPrefs.ClampSubtitleScale(0.1), "Scale lower clamp");
        Assert.Equal(3.0, PlayerPrefs.ClampSubtitleScale(9.0), "Scale upper clamp");
        Assert.Equal(1.25, PlayerPrefs.ClampSubtitleScale(1.254), "Scale rounding");
        Assert.Equal(0.0, PlayerPrefs.ClampSubtitlePosition(-10), "Position lower clamp");
        Assert.Equal(150.0, PlayerPrefs.ClampSubtitlePosition(220), "Position upper clamp");
        Assert.Equal(95.0, PlayerPrefs.ClampSubtitlePosition(94.6), "Position rounding");

        var prefsFile = Path.Combine(Folder(), "preferences.json");
        var saved = new PlayerPrefs
        {
            AssOverride = "force",
            SubtitleBold = true,
            SubtitleScale = 1.25,
            SubtitlePosition = 95,
            Font = "IBM Plex Sans Arabic",
            Color = "#FFE066",
            Outline = "2.5",
            Background = "#B3000000",
        };
        LocalFiles.Write(prefsFile, saved);
        var loaded = LocalFiles.Read<PlayerPrefs>(prefsFile);
        Assert.Equal("force", loaded.AssOverride, "Roundtrip AssOverride");
        Assert.True(loaded.SubtitleBold, "Roundtrip SubtitleBold");
        Assert.Equal(1.25, loaded.SubtitleScale ?? 0, "Roundtrip SubtitleScale");
        Assert.Equal(95.0, loaded.SubtitlePosition ?? 0, "Roundtrip SubtitlePosition");
        Assert.Equal("IBM Plex Sans Arabic", loaded.Font, "Roundtrip Font");
        Assert.Equal("#FFE066", loaded.Color, "Roundtrip Color");
        Assert.Equal("2.5", loaded.Outline, "Roundtrip Outline");
        Assert.Equal("#B3000000", loaded.Background, "Roundtrip Background");
    }

    [Test]
    public static void Seek_chapter_lookup_and_skip_chapter_names()
    {
        Track[] chapters =
        [
            new(0, "1   Prologue", "Prologue", Start: 0),
            new(1, "2   OP1", "OP1", Start: 45),
            new(2, "3   Main Part", "Main Part", Start: 135),
            new(3, "4   Ending Theme", "Ending Theme", Start: 1260),
        ];
        Assert.Equal("", PlayerWindow.ChapterAt(null, 10), "Null chapters");
        Assert.Equal("", PlayerWindow.ChapterAt([], 10), "Empty chapters");
        Assert.Equal("Prologue", PlayerWindow.ChapterAt(chapters, 0), "Start of first chapter");
        Assert.Equal("OP1", PlayerWindow.ChapterAt(chapters, 90), "Inside second chapter");
        Assert.Equal("Main Part", PlayerWindow.ChapterAt(chapters, 135), "Exact boundary");
        Assert.Equal("Ending Theme", PlayerWindow.ChapterAt(chapters, 1400), "Past last start");
        Assert.Equal("", PlayerWindow.ChapterAt([new(0, "1   Unknown", "Unknown", Start: 30)], 10), "Before first chapter");

        string[] intros = ["intro", "opening", "Opening Theme", "opening credits", "Intro Theme", "op", "OP1", "op2", "المقدمة", "شارة البداية", "البداية"];
        foreach (var name in intros)
            Assert.Equal(1, PlayerWindow.ChapterKind([new(0, name, name)], 0), $"Intro match for {name}");

        string[] outros = ["ending", "Ending Theme", "end credits", "credits", "Outro", "ed", "ED1", "ed2", "شارة النهاية", "النهاية"];
        foreach (var name in outros)
            Assert.Equal(2, PlayerWindow.ChapterKind([new(0, name, name)], 0), $"Outro match for {name}");

        Assert.Equal(0, PlayerWindow.ChapterKind([new(0, "Episode", "Episode")], 0), "Regular chapter");
        Assert.Equal(0, PlayerWindow.ChapterKind(chapters, -1), "Negative index");
        Assert.Equal(0, PlayerWindow.ChapterKind(chapters, chapters.Length), "Out of bounds index");
    }

    [Test]
    public static void Seek_chapter_marker_fractions_filter_bounds_and_order()
    {
        Track[] chapters =
        [
            new(0, "Start", "Start", Start: 0),
            new(1, "OP", "OP", Start: 90),
            new(2, "Main", "Main", Start: 600),
            new(3, "Dup", "Dup", Start: 90),
            new(4, "End", "End", Start: 1200),
            new(5, "Past", "Past", Start: 1500),
        ];
        Assert.Equal(0, PlayerWindow.ChapterMarkerFractions(null, 1200).Length, "Null chapters");
        Assert.Equal(0, PlayerWindow.ChapterMarkerFractions(chapters, 0).Length, "Zero duration");
        var marks = PlayerWindow.ChapterMarkerFractions(chapters, 1200);
        Assert.Equal(2, marks.Length, "Only interior distinct chapters");
        Assert.True(Math.Abs(marks[0] - 0.075) < 0.001, "First marker fraction");
        Assert.True(Math.Abs(marks[1] - 0.5) < 0.001, "Second marker fraction");
    }

    [Test]
    public static void Hold_speed_state_boosts_to_2x_and_restores_previous_speed()
    {
        var hold = new HoldSpeedState();
        var (activated, target) = hold.Begin(1.25);
        Assert.True(activated && Math.Abs(target - 2.0) < 0.001, "Boosts 1.25x to 2x");
        Assert.True(hold.Active, "Hold becomes active");
        var (repeat, _) = hold.Begin(2.0);
        Assert.True(!repeat, "Repeated begin does not overwrite previous speed");
        var (restored, prev) = hold.End();
        Assert.True(restored && Math.Abs(prev - 1.25) < 0.001, "Restores original 1.25x speed");
        Assert.True(!hold.Active && !hold.End().Restored, "Second end is a no-op");

        var fast = new HoldSpeedState();
        var (_, fastTarget) = fast.Begin(2.5);
        Assert.True(Math.Abs(fastTarget - 2.5) < 0.001, "Does not slow down speeds above 2x");
    }

    [Test]
    public static void Auto_skip_intro_triggers_once_per_chapter()
    {
        Assert.True(PlayerWindow.ShouldAutoSkipIntro(true, 1, 0, 3, "ep1.mkv", null, -1), "Skips intro chapter");
        Assert.True(!PlayerWindow.ShouldAutoSkipIntro(false, 1, 0, 3, "ep1.mkv", null, -1), "Disabled does not skip");
        Assert.True(!PlayerWindow.ShouldAutoSkipIntro(true, 2, 0, 3, "ep1.mkv", null, -1), "Does not auto-skip outro");
        Assert.True(!PlayerWindow.ShouldAutoSkipIntro(true, 1, 2, 3, "ep1.mkv", null, -1), "Does not skip last chapter");
        Assert.True(!PlayerWindow.ShouldAutoSkipIntro(true, 1, 0, 3, "ep1.mkv", "ep1.mkv", 0), "Does not re-skip same chapter");
        Assert.True(PlayerWindow.ShouldAutoSkipIntro(true, 1, 0, 3, "ep2.mkv", "ep1.mkv", 0), "Skips intro on next episode");
    }

    [Test]
    public static void Mouse_hold_consumes_only_its_own_click()
    {
        var hold = new HoldSpeedState();
        hold.NewMousePress();
        hold.Begin(1.25, fromMouse: true);
        Assert.True(hold.MousePressConsumed, "MouseClick before MouseUp must not pause");
        hold.End();
        Assert.True(hold.MousePressConsumed, "Leaving the surface cannot turn a hold into a tap");
        hold.NewMousePress();
        Assert.True(!hold.MousePressConsumed, "Next click must work");
        hold.Begin(1.25);
        Assert.True(!hold.MousePressConsumed, "Space does not consume mouse clicks");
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
