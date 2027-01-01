using System.Diagnostics;
using UTA.Library;
namespace UTA.Tests;

public static class LibraryPerfTests
{
    [Test]
    public static void Artwork_shares_decodes_refreshes_and_evicts_cold_entries()
    {
        var cache=new Hub.ArtworkCache();
        var path=Path.Combine(Path.GetTempPath(),"fixture.bmp");
        using(var bitmap=new System.Drawing.Bitmap(32,48))bitmap.Save(path,System.Drawing.Imaging.ImageFormat.Bmp);
        var first=cache.Load(path,32,1,default);
        var second=cache.Load(path,32,1,default);
        var image=first.GetAwaiter().GetResult();
        Assert.True(image is {IsFrozen:true,PixelWidth:32} && image==second.GetAwaiter().GetResult(),"Share the frozen image");
        System.Windows.Media.Imaging.BitmapSource? Read(long stamp,int width=32)=>
            cache.Load(path,width,stamp,default).GetAwaiter().GetResult();
        var cold=Read(2);
        Assert.True(cold!=image && Read(1,16)?.PixelWidth==16,"Respect timestamp and size");
        for(int i=3;i<=40;i++){Read(i);Assert.True(Read(1)==image,"Keep hot art");}
        Assert.True(Read(2)!=cold,"Evict cold art");
        cache.Clear();
        Assert.True(Read(1)!=image,"Release cached images on shutdown");
        var missing=path+".bmp";
        Assert.True(cache.Load(missing,32,1,default).GetAwaiter().GetResult()==null,"Missing art");
        File.Copy(path,missing);
        Assert.True(cache.Load(missing,32,1,default).GetAwaiter().GetResult()!=null,"Retry failures");
    }

    [Test]
    public static void Read_series()
    {
        var folder=Directory.CreateTempSubdirectory().FullName;
        using var db=new Catalog(folder);
        db.Put("main",new Options{Roots=[new(folder,"anime","Mixed")]});
        for(int i=1;i<=300;i++){
            var path=Path.Combine(folder,$"[Group] Example Part 2 - {i:000} [1080p].mkv");
            db.Put(path,new Asset(path,folder,"anime",1,1,DateTime.UnixEpoch,new("Example Part 2",0,-1,i,i,"","","","")));
        }
        var view=new Recognition(db);
        using var proc=Process.GetCurrentProcess();
        for(int j=0;j<7;j++){
            var cpu=proc.TotalProcessorTime;
            var bytes=GC.GetAllocatedBytesForCurrentThread();
            var sw=Stopwatch.StartNew();
            var rows=view.Read();
            sw.Stop();
            var mb=(GC.GetAllocatedBytesForCurrentThread()-bytes)/1048576d;
            Console.WriteLine($"run {j} wall {sw.Elapsed.TotalMilliseconds:F2} CPU {(proc.TotalProcessorTime-cpu).TotalMilliseconds:F2} allocated {mb:F3} MiB");
            Assert.Equal(300,rows.Length);
            Assert.Equal(1,rows.Select(a=>a.Show).Distinct().Count());
            Assert.Equal(45150,rows.Sum(a=>a.Name.Episode));
        }
    }
}
