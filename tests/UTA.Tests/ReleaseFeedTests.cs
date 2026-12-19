using System.Text.Json;
using UTA.Player;

namespace UTA.Tests;

public static class ReleaseFeedTests
{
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
