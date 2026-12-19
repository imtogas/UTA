#if PLAYER_CHECK
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using UTA.Library;
using UTA.Player;

namespace UTA.Library
{
    internal sealed partial class Hub
    {
        internal async Task Test(string dir,Action<bool,string> ok,bool net)
        {
            string src=Directory.CreateDirectory(Path.Combine(db.Folder,"Video")).FullName;
            string subs=Directory.CreateDirectory(Path.Combine(db.Folder,"Subs")).FullName;
            string FileIn(string name)=>Path.Combine(dir,name);
            void Add(string name,string original="sample.mkv")=>File.Copy(FileIn(original),Path.Combine(original=="sample.mkv"?src:subs,name));
            Add("[SubsPlease] Frieren - 01 (1080p).mkv");Add("Frieren - 01 (720p).mkv");Add("Frieren - 02.mkv");
            Add("Frieren_Episode_01.ar.ass","test.ass");Add("Frieren_Episode_02.ar.ass","test.ass");
            Add("OP_1101.ass","test.ass");Add("[Group] One Piece - 1101.mkv");Add("Frieren OVA 1.mkv");
            Add("Other - 01.mkv");Add("Frieren - 04.mkv");Add("Batch.zip","captions.zip");
            db.Put("main",new Options{Roots=[new(src,"anime","Anime"),new(subs,"subs","Subs")]});
            ok(true,"observed gaming mode "+GameMode.Busy);
            GameMode.Fixture=true;
            Open();Go("sources");
            ok(true,"sources and TMDB credit");
            await index.Scan([src,subs],default);Reload();
            ok(assets.Length==0,"ignore unsettled files");
            await Task.Delay(2050);
            await index.Scan([src,subs],default);Reload();
            foreach(var a in assets)ok(true,$"{a.Name.Title} {a.Name.Slot} {a.Name.Lang} {a.Codec} {a.Embedded}");
            var fri=shows["anime|frieren"];var w=For(fri);
            var first=fri[0];
            ok(first.Codec=="h264" && first.Audio!="" && first.Embedded.Contains("ass"),"FFmpeg tracks");
            ok(fri.Length==5 && fri.DistinctBy(x=>x.Name.Slot).Count()==4 && Missing(fri,null).StartsWith("1   #3"),"quality / OVA / missing");
            ok(matcher.Pick(first,w)?.Sub.Name.Lang=="ar","Frieren Arabic");
            ok(matcher.Pick(shows["anime|onepiece"][0],new())?.Sub.Name.Episode==1101,"OP 1101");
            var other=shows["anime|other"][0];
            ok(matcher.Pick(other,new())==null,"no cross-title");
            w.Links[other.Path]=Path.Combine(subs,"OP_1101.ass");db.Put("test",w);
            ok(matcher.Pick(other,db.For("test"))?.Score==100,"manual persistence");
            Asset Fake(string s,string kind="subs")=>new(Path.Combine(src,s),src,kind,0,1,default,MediaName.Parse(Path.Combine(src,s),kind));
            var s2=Fake("TV.Show.S02E05.1080p.WEB-DL.mkv","series");var abs=Fake("TV Show - 17.ass");var wrong=Fake("TV.Show.S01E05.ass");
            var match=new Matcher([s2,abs,wrong]);
            ok(s2.Name is {Season:2,Episode:5} && match.Pick(s2,new())==null && match.Pick(s2,new(){Offset={{2,12}}})?.Sub==abs,"absolute mapping");
            ok(Fake("Movie.Name.2025.2160p.mkv","movies").Name is {Title:"Movie Name",Year:2025,Episode:0},"movie");
            ok(Fake("اختبار الحلقة ٠٣.ass").Name.Episode==3 && Fake("Anime.S01E03-E04.mkv","series").Name.End==4,"Arabic and double");
            ok(assets.Any(x=>x.Path.Contains('|')),"ZIP subtitles");
            if(net)
            {
                using var timeout=new CancellationTokenSource(16000);
                try{
                    var results=await Metadata.Search("Frieren",false,timeout.Token);
                    var item=results.First(r=>r.Title.Contains("Frieren"));
                    var data=await Metadata.Get(item,timeout.Token);
                    w.Data=data;db.Put(first.Show,w);await Metadata.Art(db,data.Poster,timeout.Token);
                    ok(db.For(first.Show).Data?.Episodes.Count>0,"TVmaze");
                    ok(File.Exists(Metadata.ArtPath(db,db.For(first.Show).Data!.Poster)),"offline poster");
                }catch(Exception ex){ok(false,"TVmaze "+ex.Message);}
            }
            Go("home");Reload();Shot("library");ShowTitle(first.Show);Shot("title");
            Subtitles(fri,first);Edit(fri);
            void Shot(string name)
            {
                UpdateLayout();
                var bitmap=new RenderTargetBitmap((int)ActualWidth,(int)ActualHeight,96,96,PixelFormats.Pbgra32);
                bitmap.Render((Visual)Content);
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));using var stream=File.Create(FileIn(name+".png"));png.Save(stream);
            }
            GameMode.Manual=true;index.Watch();Add("Frieren - 06.mkv"); // scheduled
            Play(fri,first);
        }
        internal bool Indexed=>db.All<Asset>().Values.Any(x=>x.Name.Episode==6 && x.Kind=="anime");
        internal Viewed? Watch(string path)=>db.Get<Viewed>(path);
    }
}
namespace UTA.Player
{
    public partial class PlayerWindow
    {
        async void LibraryCheck(string[] args)
        {
            var dir=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"..","qa","player"));
            string log=Path.Combine(dir,"library.log");
            File.WriteAllText(log,"START\n");
            void Ok(bool yes,string text){File.AppendAllText(log,(yes?"PASS ":"FAIL ")+text+"\n");if(!yes)failures.Add(text);}
            async Task Wait(string name,Func<bool> condition,int count=55)
            {
                while(--count>0 && !condition())await Task.Delay(110);
                Ok(condition(),name);
            }
            try
            {
                var h=EnsureHub();
                if(args.Contains("--artcheck")){await h.CheckArtwork(Ok);return;}
                if(args.Contains("--design")){h.DesignCheck(dir,Ok);return;}
                await h.Test(dir,Ok,args.Contains("--net"));
                await Wait("MPV library ASS",()=>state is {Time:>0,Sub:2});
                Ok(!h.Indexed,"gaming pause");GameMode.Manual=false;
                string path=state!.Path;
                engine!.Cmd("seek","6","absolute+exact");
                await Wait("progress saved",()=>h.Watch(path)?.Seconds>4);
                engine.Cmd("seek","11.55","absolute+exact");
                await Wait("next episode and ASS",()=>state?.Path.EndsWith("02.mkv")==true && state.Sub==2);
                Ok(h.Watch(path)?.Done==true,"watched at end");
                Navigate("library");
                await Wait("FileSystemWatcher after playback closes",()=>h.Indexed);
            }
            catch(Exception ex){failures.Add(ex.ToString());}
            finally{foreach(var e in failures)File.AppendAllText(log,"ERROR "+e+"\n");File.AppendAllText(log,"DONE "+failures.Count+"\n");Close();}
        }
    }
}
#endif
