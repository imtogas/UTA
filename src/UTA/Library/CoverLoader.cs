using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace UTA.Library;

internal sealed partial class Hub
{
    readonly SemaphoreSlim decoding=new(2,2);
    readonly Dictionary<(string,int,long),BitmapSource> images=[];

    static BitmapSource? DecodeArt(string path,int width)
    {
        try
        {
            using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
            var bmp=new BitmapImage();
            bmp.BeginInit();
            bmp.DecodePixelWidth=width;
            bmp.CacheOption=BitmapCacheOption.OnLoad;
            bmp.StreamSource=stream;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch(Exception e) when(e is not OutOfMemoryException){return null;}
    }

    void LoadCover(Border tile,Asset[] a,bool wide=false,Asset? fallback=null)
    {
        var w=For(a);
        var dir=Path.GetDirectoryName(a[0].Path)!;
        var url=wide?w.Data?.Backdrop:w.Data?.Poster;
        LoadImage(tile,[wide?null:w.Poster,string.IsNullOrWhiteSpace(url)?null:Metadata.ArtPath(db,url),
            Path.ChangeExtension(a[0].Path,wide?".fanart.jpg":".jpg"),
            Path.Combine(dir,wide?"fanart.jpg":"poster.jpg"),Path.Combine(dir,wide?"backdrop.jpg":"folder.jpg")],
            wide?900:310,wide?null:fallback??a[0]);
    }

    void LoadImage(Border tile,string?[] paths,int width,Asset? fallback)
    {
        if(tile.IsLoaded)Start();else tile.Loaded+=Ready;
        void Ready(object sender,RoutedEventArgs args){tile.Loaded-=Ready;Start();}
        bool Stale()=>ending||Owner.LibrarySuspended||!tile.IsLoaded;
        async void Start()
        {
            try
            {
                await decoding.WaitAsync(lifetime.Token);
                try
                {
                    if(Stale())return;
                    foreach(var file in paths)
                    {
                        if(string.IsNullOrWhiteSpace(file))continue;
                        var stamp=await Task.Run(()=>File.Exists(file)?File.GetLastWriteTimeUtc(file).Ticks:0,lifetime.Token);
                        if(Stale())return;
                        if(stamp==0)continue;
                        var key=(file,width,stamp);
                        if(!images.TryGetValue(key,out var image))
                        {
                            image=await Task.Run(()=>DecodeArt(file,width),lifetime.Token);
                            if(Stale())return;
                            if(image==null)continue;
                            if(images.Count>=40)images.Remove(images.Keys.First());
                            images[key]=image;
                        }
                        tile.Background=new ImageBrush(image){Stretch=Stretch.UniformToFill,
                            RelativeTransform=arabic()?new ScaleTransform(-1,1,.5,.5):Transform.Identity};
                        return;
                    }
                }
                finally{decoding.Release();}
                if(fallback!=null&&!Stale())LocalArt(tile,fallback);
            }
            catch(OperationCanceledException){}
            catch(Exception ex){if(!ending)Player.AppLog.Write(db.Folder,ex.Message);}
        }
    }

    void PosterHover(Border poster)
    {
        if(!SystemParameters.ClientAreaAnimation||Owner.Testing)return;
        var lift=new TranslateTransform();
        poster.RenderTransform=lift;
        void Move(double y)=>lift.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(y,TimeSpan.FromMilliseconds(125)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
        poster.MouseEnter+=(_,_)=>Move(-3);
        poster.MouseLeave+=(_,_)=>Move(0);
    }
}
