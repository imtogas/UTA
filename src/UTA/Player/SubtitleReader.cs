using FFmpeg.AutoGen;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text.RegularExpressions;
using UTA.Engine.Share;

namespace UTA.Player;

internal record SubtitleLine(double Start,double End,string Text,BitmapSource? Image=null);
internal sealed class SubtitleData
{
    public List<SubtitleLine> Lines=[];
    public bool Indexed;
    public bool Bitmap;
    public bool Partial;
}

// Independent read-only demuxer. No video decoding and no changes to mpv's playback cursor.
internal static unsafe class SubtitleReader
{
    internal static string Plain(string text,bool ass)
    {
        if(ass){
            var fields=text.Split(',',9);
            if(fields.Length<9)return "";
            text=fields[8];
            if(Regex.IsMatch(text,@"\{[^}]*\\p[1-9]"))return "";
            text=Regex.Replace(text,@"\{[^}]*\}","").Replace("\\N"," ").Replace("\\n"," ").Replace("\\h"," ");
        }
        return System.Net.WebUtility.HtmlDecode(Regex.Replace(text,@"<[^>]+>","")).Trim();
    }

    internal static SubtitleData Read(string video,Track track,double duration,double focus,CancellationToken stop,bool complete=false,Action<int>? progress=null,bool useIndex=true)
    {
        stop.ThrowIfCancellationRequested();
        bool external=!string.IsNullOrEmpty(track.External);
        string path=external?track.External:video;
        var data=new SubtitleData();
        if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||!File.Exists(path))return data;
        Scan(path,track,external,duration,focus,data,stop,complete,progress,useIndex);
        return data;
    }

    // PGS/DVD subtitles are pictures. Decode just this stream; compact the visible
    // rectangles into a bounded preview instead of storing full video-sized bitmaps.
    static BitmapSource? Picture(AVSubtitle* sub,ref long budget)
    {
        if(sub->num_rects is 0 or >128||sub->rects==null)return null;
        var rects=new List<nint>();
        int height=0,width=0;
        for(int i=0;i<sub->num_rects;i++){
            var r=sub->rects[i];
            if(r==null||r->w is <1 or >8192||r->h is <1 or >8192||r->data[0]==null||r->data[1]==null||
                r->nb_colors is <1 or >256||r->linesize[0]<r->w||r->linesize[0]>32768)continue;
            rects.Add((nint)r);width=Math.Max(width,r->w);height+=r->h;
        }
        if(width==0)return null;
        double scale=Math.Min(1,Math.Min(230d/width,88d/height));
        int w=Math.Max(1,(int)(width*scale)),h=Math.Max(1,(int)(height*scale));
        if((budget-=4*w*h)<0)return null;
        var pixels=new int[w*h];
        int top=0;
        foreach(var ptr in rects){
            var r=(AVSubtitleRect*)ptr;
            int left=(width-r->w)/2;
            for(int y=0;y<h;y++){
                int sy=y*height/h-top;
                if(sy<0||sy>=r->h)continue;
                var row=r->data[0]+sy*r->linesize[0];
                for(int x=0;x<w;x++){
                    int sx=x*width/w-left;
                    if(sx>=0&&sx<r->w&&row[sx]<r->nb_colors)pixels[y*w+x]=((int*)r->data[1])[row[sx]];
                }
            }
            top+=r->h;
        }
        var image=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);
        image.Freeze();return image;
    }

    static void Scan(string path,Track track,bool external,double duration,double focus,
        SubtitleData data,CancellationToken stop,bool complete,Action<int>? progress,bool useIndex)
    {
        AVFormatContext* ctx=null;
        AVPacket* packet=null;
        AVCodecContext* decoder=null;
        long imageBudget=48*1024*1024;
        AVDictionary* opts=null;
        AVIOInterruptCB_callback interrupt=_=>stop.IsCancellationRequested?1:0;
        try{
            bool textFile=external && Path.GetExtension(path).ToLowerInvariant() is ".srt" or ".ass" or ".ssa" or ".vtt" or ".lrc" or ".smi";
            if(textFile && new FileInfo(path).Length>16*1024*1024)return;
            if(external){
                ffmpeg.av_dict_set(&opts,"format_whitelist","ass,srt,webvtt,lrc,sami,sup,matroska,mov",0);
                ffmpeg.av_dict_set(&opts,"protocol_whitelist","file",0);
                if(ffmpeg.avformat_open_input(&ctx,path,null,&opts)<0)return;
            }else if(ClipTranscoder.OpenInput(&ctx,path)<0)return;
            int selected=-1;
            double origin=0;
            for(int i=0;i<ctx->nb_streams;i++){
                var s=ctx->streams[i];
                if(s->codecpar->codec_type!=AVMediaType.AVMEDIA_TYPE_SUBTITLE||(!external&&track.Stream!=i))continue;
                data.Bitmap=s->codecpar->codec_id is AVCodecID.AV_CODEC_ID_HDMV_PGS_SUBTITLE or AVCodecID.AV_CODEC_ID_DVD_SUBTITLE or AVCodecID.AV_CODEC_ID_DVB_SUBTITLE;
                if(data.Bitmap&&!complete){data.Partial=true;return;}
                selected=i;
                break;
            }
            if(selected<0)return;
            var selectedStream=ctx->streams[selected];
            var format=selectedStream->codecpar->codec_id;
            if(data.Bitmap){
                var codec=ffmpeg.avcodec_find_decoder(format);
                if(codec==null)return;
                decoder=ffmpeg.avcodec_alloc_context3(codec);
                if(decoder==null||ffmpeg.avcodec_parameters_to_context(decoder,selectedStream->codecpar)<0)return;
                decoder->pkt_timebase=selectedStream->time_base;
                if(ffmpeg.avcodec_open2(decoder,codec,null)<0)return;
            }
            if(complete&&useIndex&&!external&&format is AVCodecID.AV_CODEC_ID_ASS or AVCodecID.AV_CODEC_ID_SUBRIP){
                var tag=ffmpeg.av_dict_get(selectedStream->metadata,"NUMBER_OF_FRAMES",null,ffmpeg.AV_DICT_IGNORE_SUFFIX);
                if(tag!=null&&int.TryParse(System.Runtime.InteropServices.Marshal.PtrToStringUTF8((nint)tag->value),out var count)
                    &&MatroskaLines.TryRead(path,selected,count,format==AVCodecID.AV_CODEC_ID_ASS,data,stop,progress))return;
            }
            // First show nearby cues. The full pass discards other tracks and never decodes video.
            ctx->interrupt_callback.callback=interrupt;
            ctx->interrupt_callback.opaque=null;
            if(complete)
                for(int i=0;i<ctx->nb_streams;i++)
                    if(i!=selected)ctx->streams[i]->discard=AVDiscard.AVDISCARD_ALL;
            bool window=!textFile&&new FileInfo(path).Length>64L*1024*1024;
            double start=0,until=double.MaxValue;
            if(window&&ctx->start_time!=ffmpeg.AV_NOPTS_VALUE)origin=ctx->start_time/1e6;
            if(window&&!complete){
                data.Partial=true;
                if(duration<=0)return;
                double span=Math.Clamp(96d*1024*1024*duration/new FileInfo(path).Length,8,75);
                start=Math.Max(0,focus-span);
                until=focus+span;

                long at=(long)((start+origin)*1e6);
                if(start>0 && ffmpeg.av_seek_frame(ctx,-1,at,ffmpeg.AVSEEK_FLAG_BACKWARD)<0)return;
            }
            packet=ffmpeg.av_packet_alloc();
            if(packet==null)return;
            data.Partial=true;
            long chars=0,bytes=0;
            int reported=-1;
            for(int n=0;complete||(n<80000&&bytes<256L*1024*1024);n++){
                stop.ThrowIfCancellationRequested();
                ffmpeg.av_packet_unref(packet);
                int status=ffmpeg.av_read_frame(ctx,packet);
                if(status<0){
                    if(status==ffmpeg.AVERROR_EOF)data.Partial=window&&!complete;
                    break;
                }
                bytes+=packet->size;
                int i=packet->stream_index;
                if(packet->pts==ffmpeg.AV_NOPTS_VALUE)continue;
                var s=ctx->streams[i];
                double scale=ffmpeg.av_q2d(s->time_base);
                double time=packet->pts*scale-origin;
                if(complete&&duration>0&&time>=0&&time<=duration){
                    int percent=(int)(100*time/duration);
                    if(percent>reported){reported=percent;progress?.Invoke(percent);}
                }
                if(time>until&&s->codecpar->codec_type==AVMediaType.AVMEDIA_TYPE_VIDEO)break;
                if(i!=selected||!double.IsFinite(time))continue;
                double end=time+Math.Max(0,packet->duration)*scale;
                if(packet->size is <=0 or >1048576)continue;
                if(data.Lines.Count>=150000||chars>16000000){data.Partial=true;break;}
                if(decoder!=null){
                    AVSubtitle sub=default;
                    int got=0;
                    try{
                        if(ffmpeg.avcodec_decode_subtitle2(decoder,&sub,&got,packet)<0||got==0)continue;
                        if(data.Lines.Count>0&&data.Lines[^1].End>time)
                            data.Lines[^1]=data.Lines[^1] with{End=time};
                        if(sub.num_rects==0)continue;
                        var image=Picture(&sub,ref imageBudget);
                        data.Lines.Add(new(time,end>time?end:time+5,image==null?"#"+(data.Lines.Count+1):"",image));
                    }finally{ffmpeg.avsubtitle_free(&sub);}
                    continue;
                }
                var codec=s->codecpar->codec_id;
                var payload=new ReadOnlySpan<byte>(packet->data,packet->size);
                if(codec==AVCodecID.AV_CODEC_ID_MOV_TEXT){
                    if(payload.Length<2)continue;
                    int len=(payload[0]<<8)|payload[1];
                    if(len>payload.Length-2)continue;
                    payload=payload.Slice(2,len);
                }
                else if(codec is not (AVCodecID.AV_CODEC_ID_ASS or AVCodecID.AV_CODEC_ID_SSA or AVCodecID.AV_CODEC_ID_SUBRIP or AVCodecID.AV_CODEC_ID_TEXT or AVCodecID.AV_CODEC_ID_WEBVTT))continue;
                string line=Plain(Encoding.UTF8.GetString(payload),codec is AVCodecID.AV_CODEC_ID_ASS or AVCodecID.AV_CODEC_ID_SSA);
                if(line.Length>0){chars+=line.Length;data.Lines.Add(new(time,end,line));}
            }
            data.Lines.Sort((x,y)=>x.Start.CompareTo(y.Start));
        }
        finally{
            ffmpeg.av_dict_free(&opts);
            ffmpeg.av_packet_free(&packet);
            if(decoder!=null)ffmpeg.avcodec_free_context(&decoder);
            if(ctx!=null)ffmpeg.avformat_close_input(&ctx);
            GC.KeepAlive(interrupt);
        }
    }
}
