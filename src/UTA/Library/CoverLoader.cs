using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace UTA.Library;

internal sealed partial class Hub
{
    readonly SemaphoreSlim decoding=new(2,2);
    readonly ArtworkCache images=new();

    // Dispatcher-owned. Two visible shelves can request the same poster before decoding finishes.
    internal sealed class ArtworkCache
    {
        readonly Dictionary<(string Path,int Width,long Stamp),(Task<BitmapSource?> Decode,long Used)> entries=[];
        long clock;
        internal void Clear()=>entries.Clear();
        internal Task<BitmapSource?> Load(string path,int width,long stamp,CancellationToken token)
        {
            var key=(path,width,stamp);
            if(entries.TryGetValue(key,out var hit))
            {
                entries[key]=(hit.Decode,++clock);
                return hit.Decode;
            }
            if(entries.Count>=40)entries.Remove(entries.MinBy(pair=>pair.Value.Used).Key);
            var task=Task.Run(()=>DecodeArt(path,width),token);
            entries[key]=(task,++clock);
            return Complete();

            async Task<BitmapSource?> Complete()
            {
                try{return await task;}
                finally
                {
                    if((!task.IsCompletedSuccessfully||task.Result==null) &&
                        entries.TryGetValue(key,out var current)&&current.Decode==task)
                        entries.Remove(key);
                }
            }
        }
    }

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

    internal static StackPanel LoadingLines()
    {
        var lines=new StackPanel{Margin=new(7,7,7,10),IsHitTestVisible=false};
        foreach(double width in new[]{1,.82,.55})
        {
            var grid=new Grid{Height=9,Margin=new(0,4,0,4)};
            grid.ColumnDefinitions.Add(new(){Width=new(width,GridUnitType.Star)});
            grid.ColumnDefinitions.Add(new(){Width=new(1-width,GridUnitType.Star)});
            grid.Children.Add(new Border{Background=Ui.Glass.Inset,CornerRadius=new(5)});
            lines.Children.Add(grid);
        }
        return lines;
    }

    internal static WrapPanel SkeletonShelf(double width)
    {
        var shelf=new WrapPanel{IsHitTestVisible=false,MaxHeight=width*1.5+75,ClipToBounds=true};
        for(int i=0;i<6;i++)
        {
            var card=new StackPanel{Width=width,Margin=new(10,3,10,8)};
            card.Children.Add(new Border{Background=Placeholder,Height=width*1.5,CornerRadius=new(12)});
            card.Children.Add(LoadingLines());
            shelf.Children.Add(card);
        }
        return shelf;
    }

    static readonly Brush Placeholder=CreatePlaceholder(false);
    static readonly Brush LandscapeSkeleton=CreatePlaceholder(true);
    // Two reusable drawings instead of per-tile timers or animated masks.
    static Brush CreatePlaceholder(bool landscape)
    {
        double h=landscape?90:240;
        var drawing=new DrawingGroup();
        using(var dc=drawing.Open())
        {
            var baseLayer=new LinearGradientBrush(Color.FromRgb(36,27,40),Color.FromRgb(45,32,47),24);
            baseLayer.GradientStops.Insert(1,new(Color.FromRgb(78,54,72),.42));
            dc.DrawRectangle(baseLayer,null,new Rect(0,0,160,h));
            var bar=new SolidColorBrush(Color.FromArgb(34,255,255,255));
            dc.DrawRoundedRectangle(bar,null,new Rect(13,h-39,103,8),4,4);
            dc.DrawRoundedRectangle(bar,null,new Rect(13,h-23,65,6),3,3);
            dc.DrawRoundedRectangle(bar,null,new Rect(124,10,24,15),6,6);
        }
        var brush=new DrawingBrush(drawing){Stretch=Stretch.Fill};
        brush.Freeze();
        return brush;
    }

    // During playback reuse local artwork only, without starting a video decoder.
    internal Task<BitmapSource?> NextArtwork(QueuePlan plan,Asset file,bool episodeList=false,bool backdrop=false)
    {
        bool safe=Done(file)||(!db.Options.HideSpoilers&&!db.Options.HideEpisodeImages);
        bool showFrame=safe||episodeList&&!db.Options.HideEpisodeImages;
        if(!backdrop&&showFrame&&previews.TryGetValue((file.Path,file.Stamp),out var image))
            return Task.FromResult<BitmapSource?>(image);
        var paths=LandscapePaths(plan.Work,plan.Files.Values,file,safe);
        if(episodeList&&showFrame)
            paths=[Path.ChangeExtension(file.Path,".jpg"),Path.ChangeExtension(file.Path,".png"),..paths];
        return Task.Run(()=>paths.Where(p=>!string.IsNullOrWhiteSpace(p))
            .Select(p=>DecodeArt(p!,backdrop?960:200)).FirstOrDefault(b=>b!=null),lifetime.Token);
    }

    internal Viewed? QueueView(Asset file)=>View(file);

    internal Func<Asset,string> QueueLabels(QueuePlan plan)
    {
        var episodes=plan.Work.Data?.Episodes.Where(e=>e.Season>0&&e.Number>0)
            .OrderBy(e=>e.Season).ThenBy(e=>e.Number).ToArray()??[];
        bool byNumber=UseProviderNumbers(episodes,plan.Files.Values.Where(x=>x.Name.Season<0)
            .Select(x=>x.Name.Episode).DefaultIfEmpty(1));
        bool hide=db.Options.HideSpoilers;
        return file=>{
            if(file.Name.Episode<=0)return Path.GetFileNameWithoutExtension(file.Path);
            var name=EpisodeLabel(file);
            if((!hide||Done(file))&&Info(file,episodes,byNumber)?.Title is {Length:>0} title)name+="  ·  "+title;
            return name;
        };
    }

    void LoadLandscape(Border tile,Asset[] title,Asset file)
    {
        bool safe=!db.Options.HideSpoilers||Done(file);
        tile.Background=LandscapeSkeleton;
        LoadImage(tile,LandscapePaths(For(title),title,file,safe),540,safe?file:null,landscape:true);
    }

    string?[] LandscapePaths(Work work,IEnumerable<Asset> title,Asset file,bool safe)
    {
        string? Cached(string? url)=>string.IsNullOrWhiteSpace(url)?null:Metadata.ArtPath(db,url);
        var folder=Path.GetDirectoryName(file.Path)!;
        var episodes=work.Data?.Episodes.Where(e=>e.Season>0&&e.Number>0).OrderBy(e=>e.Season).ThenBy(e=>e.Number).ToArray()??[];
        bool useNumbers=UseProviderNumbers(episodes,title.Where(x=>x.Name.Season<0).Select(x=>x.Name.Episode).DefaultIfEmpty(1));
        return [safe?Cached(Info(file,episodes,useNumbers)?.Still):null,Cached(work.Data?.Backdrop),
            Path.Combine(folder,"fanart.jpg"),Path.Combine(folder,"backdrop.jpg"),
            work.Poster,Cached(work.PosterUrl),Cached(work.Data?.Poster),Path.Combine(folder,"poster.jpg")];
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

    void LoadImage(Border tile,string?[] paths,int width,Asset? fallback,Action<BitmapSource>? onReady=null,bool episode=false,bool landscape=false)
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
                        var image=await images.Load(file,width,stamp,lifetime.Token);
                        if(Stale())return;
                        if(image==null)continue;
                        var art=new ImageBrush(image){Stretch=Stretch.UniformToFill,
                            RelativeTransform=arabic()?new ScaleTransform(-1,1,.5,.5):Transform.Identity};
                        ShowArt(tile,art);
                        onReady?.Invoke(image);
                        return;
                    }
                }
                finally{decoding.Release();}
                if(Stale())return;
                if(fallback!=null)LocalArt(tile,fallback,episode,landscape);
                else if(landscape)tile.Background=Ui.Glass.Surface;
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
        var tilt=new SkewTransform();
        poster.RenderTransformOrigin=new(.5,.5);
        poster.RenderTransform=new TransformGroup{Children={tilt,lift}};
        poster.MouseMove+=(_,e)=>{
            var p=e.GetPosition(poster);
            double x=p.X/Math.Max(1,poster.ActualWidth)-.5;
            double y=p.Y/Math.Max(1,poster.ActualHeight)-.5;
            tilt.AngleX=-1.6*y;tilt.AngleY=2*x;lift.X=3*x;
        };
        void Move(double y)=>lift.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(y,TimeSpan.FromMilliseconds(125)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
        var rim=new SolidColorBrush(Color.FromArgb(35,255,255,255));
        poster.BorderThickness=new(1);poster.BorderBrush=rim;
        void Light(Color color)=>rim.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(color,TimeSpan.FromMilliseconds(145)));
        poster.MouseEnter+=(_,_)=>{Move(-3);Light(B(mint).Color);};
        poster.MouseLeave+=(_,_)=>{tilt.AngleX=tilt.AngleY=lift.X=0;Move(0);Light(Color.FromArgb(35,255,255,255));};
    }
}
