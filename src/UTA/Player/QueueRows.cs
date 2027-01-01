using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using UTA.Ui;

namespace UTA.Player;

public partial class PlayerWindow
{
    readonly SemaphoreSlim queueImages=new(2,2);

    internal static void PlayQueued(PlayerSession? player,int index)
    {
        player?.Cmd("playlist-play-index",index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        player?.Set("pause","no");
    }

    internal void QueueRows(Details data,Playback? playback,Library.QueuePlan? plan,List<Mark> marks,Action<int> select)
    {
        var names=plan==null?null:hub?.QueueLabels(plan);
        var saved=marks.DistinctBy(m=>m.Path,StringComparer.OrdinalIgnoreCase)
            .ToDictionary(m=>m.Path,StringComparer.OrdinalIgnoreCase);
        bool episodes=plan?.Files.Values.Any(f=>f.Name.Episode>0)==true;
        string heading=episodes?L("الحلقات","Episodes"):L("في القائمة","Playlist");
        Label(heading+"   ·   "+data.Paths.Length,true);
        for(int n=0;n<data.Paths.Length;n++)
        {
            int index=n;
            string path=data.Paths[n];
            bool playing=playback?.Index==index;
            var file=plan?.Files.GetValueOrDefault(path);
            var prior=file!=null?hub?.QueueView(file):null;
            var seen=plan?.SessionViews.GetValueOrDefault(path)??prior;
            var mark=saved.GetValueOrDefault(path);
            if(file!=null&&mark?.Stamp!=file.Stamp)mark=null;
            double duration=playing&&playback!.Duration>0?playback.Duration:mark?.Duration??seen?.Duration??file?.Seconds??0;
            double position=playing?playback!.Time:mark?.Position??seen?.Seconds??0;
            bool done=!playing&&(seen?.Done==true||prior?.Done==true);
            string name=file!=null&&names!=null?names(file):Path.GetFileNameWithoutExtension(path);
            var row=Row(name,()=>select(index));
            row.ToolTip=Path.GetFileName(path);
            row.Padding=new(8);
            row.Margin=new(0,3,0,3);
            row.BorderThickness=new(1);
            row.BorderBrush=playing?Brush("#FF5474"):Glass.Line;
            row.Background=playing?Glass.Selected:Glass.Inset;
            var panel=new DockPanel();
            var art=new Border{Width=96,Height=54,CornerRadius=new(8),Margin=new(5,0,5,0),Background=Glass.Surface,
                Child=new PhIcon{Kind=playing?"play":"film-strip",Size=18,Foreground=Brush("#F4DEE6"),
                    HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
            DockPanel.SetDock(art,Dock.Left);
            panel.Children.Add(art);
            if(file!=null&&plan!=null)QueueImage(art,plan,file);
            var text=new StackPanel{Margin=new(6,2,6,2),VerticalAlignment=VerticalAlignment.Center};
            text.Children.Add(new TextBlock{Text=name,TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.CharacterEllipsis,
                FontWeight=FontWeights.SemiBold,Foreground=Brush("#FAF6F8"),FontSize=14,LineHeight=19,MaxHeight=38});
            string tag=playing?L("قيد التشغيل","Playing"):done?L("شاهدتها","Watched"):position>0?Clock(position):
                file?.Name.Episode>0?"":$"#{index+1:00}";
            text.Children.Add(new TextBlock{Text=duration>0?(tag.Length==0?"":tag+"   ·   ")+Clock(duration):tag,FontSize=12,Margin=new(0,3,0,5),
                Foreground=Brush(playing?"#FF92AB":"#C6BDCF")});
            var bar=new ProgressBar{Height=3,Maximum=Math.Max(1,duration),Value=done?Math.Max(1,duration):position,
                Foreground=Brush("#FF5474"),Background=Brush("#4A3B49"),BorderThickness=new(0),IsHitTestVisible=false};
            if(playing)
            {
                bar.ValueChanged+=SmoothProgress;
                bar.SetBinding(ProgressBar.MaximumProperty,new System.Windows.Data.Binding("Maximum"){Source=Seek,Mode=System.Windows.Data.BindingMode.OneWay});
                bar.SetBinding(ProgressBar.ValueProperty,new System.Windows.Data.Binding("Value"){Source=Seek,Mode=System.Windows.Data.BindingMode.OneWay});
                row.Loaded+=(_,_)=>{if(row.IsVisible)row.BringIntoView();};
            }
            text.Children.Add(bar);
            panel.Children.Add(text);
            row.Content=panel;
        }
    }

    // Decode only nearby, local artwork. Never seek the playing file to draw the queue.
    void QueueImage(Border tile,Library.QueuePlan plan,Library.Asset file)
    {
        bool pending=false,loaded=false;
        bool Nearby()
        {
            if(!tile.IsVisible||!Scroll.IsAncestorOf(tile))return false;
            double y=tile.TranslatePoint(new Point(),Scroll).Y;
            return y>=-110&&y<=Scroll.ActualHeight+60;
        }
        async void Check()
        {
            if(pending||loaded||hub==null||!Nearby())return;
            pending=true;
            await queueImages.WaitAsync();
            try
            {
                if(!Nearby()||ending)return;
                var image=await hub.NextArtwork(plan,file,episodeList:true);
                if(!tile.IsLoaded||ending)return;
                loaded=true;
                Scroll.ScrollChanged-=Moved;
                if(image==null)return;
                tile.Background=new ImageBrush(image){Stretch=Stretch.UniformToFill,
                    RelativeTransform=prefs.Arabic?new ScaleTransform(-1,1,.5,.5):Transform.Identity};
                tile.Child=null;
            }
            catch(OperationCanceledException){}
            catch(Exception ex){AppLog.Write(folder,ex.Message);}
            finally{pending=false;queueImages.Release();}
        }
        void Moved(object sender,ScrollChangedEventArgs args)=>Check();
        tile.Loaded+=(_,_)=>{if(!loaded){Scroll.ScrollChanged+=Moved;Check();}};
        tile.Unloaded+=(_,_)=>Scroll.ScrollChanged-=Moved;
    }
}
