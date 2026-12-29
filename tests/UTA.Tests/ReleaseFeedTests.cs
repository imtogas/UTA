using System.Text.Json;
using UTA.Player;

namespace UTA.Tests;

public static class ReleaseFeedTests
{
    [Test]
    public static void Update_exits_capture_once_and_never_forces_a_busy_engine()
    {
        int requests=0;
        bool live=false;
        Task<string?> Exit(){requests++;live=false;return Task.FromResult<string?>("ok");}
        bool Stop()=>PlayerWindow.StopForUpdate(()=>live,Exit,default,0).GetAwaiter().GetResult();
        Assert.True(Stop()&&requests==0,"No engine");
        live=true;
        Assert.True(Stop()&&requests==1&&!live,"Replay closes normally");
        Assert.True(!PlayerWindow.StopForUpdate(()=>true,()=>Task.FromResult<string?>("ok"),default,0).Result,"Pending save blocks setup");
        var args=PlayerWindow.SetupCommand("setup.exe").ArgumentList;
        Assert.True(args.Contains("/SILENT")&&args.Contains("/UTAUpdate=1")&&args.Contains("/NORESTART"),"Only UTA restarts");
    }

    [Test]
    public static void Only_official_public_repository_is_accepted()
    {
        static bool Accepted(long id,string name,bool hidden)=>ReleaseFeed.IsPublicSource(
            JsonSerializer.SerializeToElement(new {id,full_name=name,@private=hidden}));
        Assert.True(Accepted(1503416863,"imtogas/UTA",false),"public release");
        Assert.True(!Accepted(1503416863,"imtogas/UTA",true),"private");
        Assert.True(!Accepted(123,"imtogas/UTA",false),"different id");
        Assert.True(!Accepted(1503416863,"other/UTA",false),"different owner");
    }

    [Test]
    public static void New_release_displays_notes_before_install()
    {
        var release=JsonSerializer.SerializeToElement(new {tag_name="v1.8.3",draft=false,prerelease=false,
            body="  تحديث المكتبة  ",assets=new[]{new {name="UTA-1.8.3-Setup.exe",id=7L,size=120L,digest="sha256:"+new string('1',64)}}});
        Assert.Equal("تحديث المكتبة",ReleaseFeed.Parse(release,new Version(1,8,2))!.Notes);
        Assert.True(ReleaseFeed.Parse(release,new Version(1,8,3))==null,"skip installed version");
    }
    [Test]
    public static void Download_progress_completes_only_after_integrity_check()
    {
        var bytes=new byte[200000];
        var digest=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
        var offer=new ReleaseOffer(new Version(2,0,1),1,bytes.Length,digest,"");
        List<long> seen=[];
        void Copy(ReleaseOffer expected,CancellationToken stop=default)
        {
            seen.Clear();
            using var input=new MemoryStream(bytes);
            ReleaseFeed.CopyVerified(expected,input,Stream.Null,stop,seen.Add).GetAwaiter().GetResult();
        }
        Copy(offer);
        Assert.True(seen.Count>=2 && seen[0]>0 && seen[^1]==bytes.Length && seen.SequenceEqual(seen.Order()),"Progress");
        foreach(var bad in new[]{offer with{Bytes=bytes.Length-1},offer with{Bytes=bytes.Length+1},offer with{Digest=new string('0',64)}})
        {
            try{Copy(bad);throw new Exception("Accepted invalid payload");}
            catch(InvalidDataException){Assert.True(!seen.Contains(bad.Bytes),"False completion");}
        }
        try{Copy(offer,new CancellationToken(true));throw new Exception("Ignored cancellation");}
        catch(OperationCanceledException){}
    }

    static ReleaseOffer? Offer(string tag="v1.8.1",bool draft=false,bool prerelease=false,
        string name="UTA-1.8.1-Setup.exe",string? digest=null,long size=100)
    {
        var json=JsonSerializer.SerializeToElement(new {
            tag_name=tag,draft,prerelease,
            assets=new[]{new {name,id=123L,size,digest=digest??"sha256:"+new string('a',64)}}
        });
        return ReleaseFeed.Parse(json,new Version(1,8,0));
    }

    [Test]
    public static void Only_newer_published_versions_are_offered()
    {
        Assert.True(Offer() is {Asset:123,Bytes:100},"valid setup");
        Assert.True(Offer(draft:true)==null&&Offer(prerelease:true)==null,"unpublished or preview");
        foreach(var tag in new[]{"v1.8.0","v1.7.4","v1.8.1-beta","v1.8","v1.8.1.0","v01.8.1"})
            Assert.True(Offer(tag)==null,tag);
    }

    [Test]
    public static void Reject_inconsistent_update_assets()
    {
        foreach(var build in new Func<ReleaseOffer?>[]{()=>Offer(name:"Other.exe"),()=>Offer(size:0),
            ()=>Offer(size:536870913),()=>Offer(digest:"sha256:"+new string('g',64)),()=>Offer(digest:"")})
        {
            try{build();}
            catch(InvalidDataException){continue;}
            throw new Exception("Invalid update accepted");
        }
    }
}
