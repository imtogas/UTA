using UTA.Library;
using UTA.Player;
namespace UTA.Tests;

public static class EpisodeTests
{
    [Test]
    public static void Structural_numbers_are_not_episode_ranges()
    {
        void Check(string path,string title,int episode,int season=-1,string part="",int? end=null){
            var n=MediaName.Parse(Path.Combine(Path.GetTempPath(),"anime",path),"anime");
            Assert.Equal(title,n.Title,path);Assert.Equal(episode,n.Episode,path);Assert.Equal(season,n.Season,path);
            Assert.Equal(part,n.Part,path);Assert.Equal(end??episode,n.End,path);
        }
        Check("[DB]Haikyuu!! To the Top Part 2_-_11_(Dual Audio_10bit_BD1080p_x265).mkv","Haikyuu!! To the Top Part 2",11);
        Check("Title Part II - 03.mkv","Title Part II",3);
        Check("86 - 01.mkv","86",1);
        Check("Show 99 - 04.mkv","Show 99",4);
        Check("Title Cour 2 - 15.mkv","Title Cour 2",15);
        Check("Title Season 2 - 03.mkv","Title",3,2);
        Check("Title 2nd Season - 11.mkv","Title",11,2);
        Check("Title Part 2.mkv","Title Part 2",0);
        Check(@"Title\Part 2\11.mkv","Title Part 2",11);
        Check(@"Title\Season 2\03.mkv","Title",3,2);
        Check("ハイキュー!! 第2クール 第11話.mkv","ハイキュー!! 第2クール",11);
        Check("Modern.Family.S03E07.mkv","Modern Family",7,3);
        Check("[Judas] Cowboy Bebop - S01E26.mkv","Cowboy Bebop",26,1);
        Check("One Piece - 1101.mkv","One Piece",1101);
        Check("Title - 02-04.mkv","Title",2,-1,"",4);
        Check("Title Part 2 NCED01.mkv","Title Part 2",0,-1,"Extra");
        Check("Title Part 2 Special 01.mkv","Title Part 2",1,0,"Special");
        Check("Show Season 2 Part 2 - 09.mkv","Show Part 2",9,2);
        Check("Show 2nd Season - 03v2.ass","Show",3,2);
        Check("Title Part 2 NCOP.mkv","Title Part 2",0,-1,"Extra");
        Check("Show - 04 OVA 1.mkv","Show - 04",1,0,"OVA");
        Check("Series Part 2 - 07-08.mkv","Series Part 2",7,-1,"",8);
        Check("Anime Part 2 - 04 [1080p].ar.ass","Anime Part 2",4);
        Check("Title (Part II) - 04.mkv","Title Part II",4);
        Check("Title - 02 - 04.mkv","Title",2,-1,"",4);
        Check("Anime Part 2 - 03 BD1080p x265.mkv","Anime Part 2",3);
        Assert.Equal("Title Part II",MediaName.PartAlias("Title Part 2"));
    }
    [Test]
    public static void All_combines_mixed_numbering_and_skips_extras()
    {
        var folder=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).FullName;
        using var db=new Catalog(folder);
        db.Put("main",new Options{Roots=[new(folder,"anime","Mixed")]});
        string Add(string stem,int value){
            var path=Path.Combine(folder,"[DB]Example - "+stem+".mkv");
            File.WriteAllText(path,value.ToString());
            var f=new FileInfo(path);
            db.Put(path,new Asset(path,folder,"anime",f.LastWriteTimeUtc.Ticks,f.Length,DateTime.UtcNow,MediaName.Parse(path,"anime")));
            return path;
        }
        var originals=Enumerable.Range(1,25).Reverse().Select(i=>Add(i<=2?$"S01E{i:00}":$"{i:00}",i)).ToArray();
        var extras=Enumerable.Range(1,8).Select(i=>Add($"NCOP{i}",0)).ToArray();
        var title=db.Recognized();
        Assert.Equal(33,title.Length);
        Assert.Equal(23,EpisodeRename.Slots(title,-1).Count);
        Assert.Equal(2,EpisodeRename.Slots(title,1).Count);
        var slots=EpisodeRename.Slots(title,null);
        Assert.Equal(25,slots.Count);
        var plan=EpisodeRename.Plan(slots,1,-1,false);
        var key=slots[0][0].Show;
        EpisodeRename.Apply(db,key,plan);
        for(int i=1;i<=25;i++)
            Assert.Equal(i.ToString(),File.ReadAllText(Path.Combine(folder,$"Example - Episode {i}.mkv")));
        Assert.True(extras.All(p=>File.ReadAllText(p)=="0"),"Extras untouched");
        Assert.Equal(25,EpisodeRename.Slots(db.Recognized(),-1).Count);
        EpisodeRename.Apply(db,key,[],true);
        Assert.True(originals.All(File.Exists),"Undo restored 25 files");
        var picked=EpisodeRename.Plan([slots[5],slots[1],slots[4]],1,-1,false);
        EpisodeRename.Apply(db,key,picked);
        Assert.Equal("6",File.ReadAllText(picked[0].To));
        Assert.Equal("2",File.ReadAllText(picked[1].To));
        Assert.Equal("5",File.ReadAllText(picked[2].To));
        Assert.True(File.Exists(slots[0][0].Path),"Unselected file unchanged");
        EpisodeRename.Apply(db,key,[],true);
        Assert.True(originals.All(File.Exists),"Manual batch undo");
    }

    [Test]
    public static void Rename_and_undo_keep_progress_and_subtitles()
    {
        string folder=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString())).FullName;
        using var db=new Catalog(folder);
        db.Put("main",new Options{Roots=[new(folder,"anime","Example")]});
        string Add(string file,string kind="anime"){
            string path=Path.Combine(folder,file);
            File.WriteAllText(path,file);
            var info=new FileInfo(path);
            db.Put(path,new Asset(path,folder,kind,info.LastWriteTimeUtc.Ticks,info.Length,DateTime.UtcNow,MediaName.Parse(path,kind)));
            return path;
        }
        var a=Add("Series Part 2 - Episode 1.mkv");var b=Add("Series Part 2 - Episode 2.mkv");
        var c=Add("Series Part 2 - 10.mkv");
        var sub=Add("Series Part 2 - 01.ar.ass","subs");
        var all=db.Recognized();
        var files=all.Where(x=>x.Kind!="subs").OrderBy(x=>x.Name.Episode).ToArray();
        Assert.True(Hub.Missing(files,null).StartsWith("7 "),"Gaps");
        var meta=new Meta("Series Part 2","","","","","","finished",24,1,3,"","","",[],
            [new(1,13,"First",24,"",""),new(1,14,"Second",24,"",""),new(1,15,"Third",24,"","")]);
        var shifted=files.Select((x,i)=>x with{Name=x.Name with{Episode=13+i,End=13+i}}).ToArray();
        Assert.Equal("",Hub.Missing(shifted,meta));
        Assert.Equal("First",Hub.Info(shifted[0],meta.Episodes.ToArray(),true)!.Title);
        Assert.True(Metadata.MatchesTitle(new MatchOption("Kitsu",1,"Original","","",["Series Part 2"]),"seriespart2",0),"Part alias");
        string key=files[0].Show;
        db.Put(key,new Work{Favorite=true,Links=new(){{b,sub}}});
        db.Put(a,new Viewed(30,120,false,DateTime.UtcNow));
        db.Put(a,new WatchEvent(DateTime.UtcNow,30,120));
        new TrackStore(folder).Save(new TrackSelection(a,files[0].Stamp){External=[sub]});
        LocalFiles.Write(Path.Combine(folder,"progress.json"),new[]{new Mark(a,files[0].Stamp,30,120,DateTime.UtcNow)});
        var plan=EpisodeRename.Plan([[files[1]],[files[0]],[files[2]]],1,-1,false);
        File.WriteAllText(plan[2].To,"collision");
        bool blocked=false;
        try{EpisodeRename.Apply(db,key,plan);}catch(IOException){blocked=true;}
        Assert.True(blocked&&File.ReadAllText(plan[2].To)=="collision","Refuse overwrite");
        File.Delete(plan[2].To);
        using(var held=File.Open(c,FileMode.Open,FileAccess.Read,FileShare.None)){
            bool failed=false;
            try{EpisodeRename.Apply(db,key,plan);}catch(IOException){failed=true;}
            Assert.True(failed&&File.Exists(a)&&File.Exists(b)&&db.Get<Viewed>(a)?.Seconds==30,"Rollback on locked file");
        }
        EpisodeRename.Apply(db,key,plan);
        Assert.Equal(Path.GetFileName(a),File.ReadAllText(b));
        Assert.Equal(30d,db.Get<Viewed>(b)!.Seconds);
        Assert.Equal(30d,db.Get<WatchEvent>(b)!.Seconds);
        Assert.Equal(sub,db.For(key).Links[a]);
        Assert.Equal(sub,new TrackStore(folder).Load(b).External.Single());
        Assert.Equal(b,new ProgressStore(folder).Read().Single().Path);
        var current=db.Recognized();
        Assert.Equal(sub,new Matcher(current).Pick(current.Single(x=>x.Path==b),db.For(key))!.Sub.Path);
        db.Put(b,new Viewed(47,120,false,DateTime.UtcNow));
        EpisodeRename.Apply(db,key,[],true);
        Assert.Equal(47d,db.Get<Viewed>(a)!.Seconds);
        Assert.True(File.Exists(c)&&File.Exists(sub)&&db.For(key).Favorite,"Undo");
        Assert.Equal("Series Part 2 - S03E09.mkv",Path.GetFileName(EpisodeRename.Plan([[files[0]]],9,3,true)[0].To));
    }
}
