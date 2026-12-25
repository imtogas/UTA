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

    void LoadOnApproach(Border tile,Asset[] title,ScrollViewer shelf,Asset? resume=null)
    {
        void Check()
        {
            if(!tile.IsLoaded||!shelf.IsAncestorOf(tile))return;
            var x=tile.TranslatePoint(new Point(),shelf).X;
            if(x < -2*tile.ActualWidth || x>shelf.ActualWidth+tile.ActualWidth)return;
            shelf.ScrollChanged-=Scrolled;
            tile.Loaded-=Ready;
            if(resume!=null)LoadLandscape(tile,title,resume);else LoadCover(tile,title);
        }
        void Scrolled(object sender,ScrollChangedEventArgs args)=>Check();
        void Ready(object sender,RoutedEventArgs args){shelf.ScrollChanged+=Scrolled;Check();}
        tile.Loaded+=Ready;
        tile.Unloaded+=(_,_)=>shelf.ScrollChanged-=Scrolled;
    }

    static readonly Brush Placeholder=CreatePlaceholder();
    static Brush CreatePlaceholder()
    {
        var brush=new LinearGradientBrush(Color.FromRgb(30,38,46),Color.FromRgb(46,58,66),55);
        brush.Freeze();
        return brush;
    }

    void LoadLandscape(Border tile,Asset[] title,Asset file)
    {
        var work=For(title);
        string? Cached(string? url)=>string.IsNullOrWhiteSpace(url)?null:Metadata.ArtPath(db,url);
        var folder=Path.GetDirectoryName(file.Path)!;
        bool safe=!db.Options.HideSpoilers||Done(file);
        tile.Background=Placeholder;
        var episodes=work.Data?.Episodes.Where(e=>e.Season>0&&e.Number>0).OrderBy(e=>e.Season).ThenBy(e=>e.Number).ToArray()??[];
        bool useNumbers=UseProviderNumbers(episodes,title.Where(x=>x.Name.Season<0).Select(x=>x.Name.Episode).DefaultIfEmpty(1));
        LoadImage(tile,[safe?Cached(Info(file,episodes,useNumbers)?.Still):null,Cached(work.Data?.Backdrop),
            Path.Combine(folder,"fanart.jpg"),Path.Combine(folder,"backdrop.jpg"),
            work.Poster,Cached(work.PosterUrl),Cached(work.Data?.Poster),Path.Combine(folder,"poster.jpg")],540,safe?file:null);
    }

    void LoadCover(Border tile,Asset[] a,bool wide=false,Asset? fallback=null,Action<BitmapSource>? onReady=null)
    {
        if(!wide)tile.Background=Placeholder;
        var w=For(a);
        var dir=Path.GetDirectoryName(a[0].Path)!;
        var url=wide?w.Data?.Backdrop:w.Data?.Poster;
        LoadImage(tile,[wide?null:w.Poster,wide||w.PosterUrl==""?null:Metadata.ArtPath(db,w.PosterUrl),
            string.IsNullOrWhiteSpace(url)?null:Metadata.ArtPath(db,url),
            Path.ChangeExtension(a[0].Path,wide?".fanart.jpg":".jpg"),
            Path.Combine(dir,wide?"fanart.jpg":"poster.jpg"),Path.Combine(dir,wide?"backdrop.jpg":"folder.jpg")],
            wide?1440:310,wide?null:fallback??a[0],onReady);
    }

    void LoadImage(Border tile,string?[] paths,int width,Asset? fallback,Action<BitmapSource>? onReady=null,bool episode=false)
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
                        var art=new ImageBrush(image){Stretch=Stretch.UniformToFill,
                            RelativeTransform=arabic()?new ScaleTransform(-1,1,.5,.5):Transform.Identity};
                        ShowArt(tile,art);
                        onReady?.Invoke(image);
                        return;
                    }
                }
                finally{decoding.Release();}
                if(fallback!=null&&!Stale())LocalArt(tile,fallback,episode);
            }
            catch(OperationCanceledException){}
            catch(Exception ex){if(!ending)Player.AppLog.Write(db.Folder,ex.Message);}
        }
    }

    // Sample only the decoded artwork in memory. Suppress dark mattes and white lettering.
    internal static Color? ArtworkTone(BitmapSource image)
    {
        if(image.PixelWidth<2||image.PixelHeight<2)return null;
        var thumb=new TransformedBitmap(image,new ScaleTransform(24d/image.PixelWidth,24d/image.PixelHeight));
        var rgb=new FormatConvertedBitmap(thumb,PixelFormats.Bgra32,null,0);
        var pixels=new byte[rgb.PixelWidth*rgb.PixelHeight*4];
        rgb.CopyPixels(pixels,rgb.PixelWidth*4,0);
        var bins=new (int weight,int r,int g,int b)[12];
        for(int i=0;i<pixels.Length;i+=4)
        {
            int r=pixels[i+2],g=pixels[i+1],b=pixels[i];
            int high=Math.Max(r,Math.Max(g,b)),low=Math.Min(r,Math.Min(g,b));
            int chroma=high-low;
            if(pixels[i+3]<160||high<48||chroma<24)continue;
            double hue=high==r?(g-b)/(double)chroma:high==g?2+(b-r)/(double)chroma:4+(r-g)/(double)chroma;
            ref var bin=ref bins[(int)Math.Round((hue+6)*2)%12];
            bin.weight+=chroma;bin.r+=r*chroma;bin.g+=g*chroma;bin.b+=b*chroma;
        }
        var best=bins.MaxBy(x=>x.weight);
        if(best.weight<900)return null;
        double scale=64d/Math.Max(best.r,Math.Max(best.g,best.b));
        return Color.FromRgb((byte)(12+best.r*scale),(byte)(13+best.g*scale),(byte)(16+best.b*scale));
    }

    void ShowArt(Border tile,ImageBrush art)
    {
        tile.Background=art;
        if(SystemParameters.ClientAreaAnimation&&!Owner.Testing)
            art.BeginAnimation(Brush.OpacityProperty,new DoubleAnimation(.2,1,TimeSpan.FromMilliseconds(185)){FillBehavior=FillBehavior.Stop});
    }

    void PosterHover(Border poster)
    {
        if(!SystemParameters.ClientAreaAnimation||Owner.Testing)return;
        var lift=new TranslateTransform();
        poster.RenderTransform=lift;
        void Move(double y)=>lift.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(y,TimeSpan.FromMilliseconds(125)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
        var rim=new SolidColorBrush(Colors.Transparent);
        poster.BorderThickness=new(1);poster.BorderBrush=rim;
        void Light(Color color)=>rim.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(color,TimeSpan.FromMilliseconds(145)));
        poster.MouseEnter+=(_,_)=>{Move(-3);Light(Color.FromArgb(165,101,223,178));};
        poster.MouseLeave+=(_,_)=>{Move(0);Light(Colors.Transparent);};
    }
}
