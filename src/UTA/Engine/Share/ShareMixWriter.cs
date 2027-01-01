using FFmpeg.AutoGen;
using static UTA.Engine.Share.ClipTranscoder;

namespace UTA.Engine.Share;

// A single pass over the same packets as the picture. No intermediate copy or video decoder.
// Only the two selected streams enter the graph. Use the editor's AAC format and peak limiter.
internal sealed unsafe class ShareMixWriter : IDisposable
{
    sealed class Channel
    {
        public AVCodecContext* Decoder;
        public AVFilterContext* Source;
        public AVRational Clock;
        public bool Done;
    }

    readonly Dictionary<int, Channel> inputs = [];
    readonly AVFormatContext* output;
    AVFilterGraph* graph;
    AVFilterContext* sink;
    AVCodecContext* encoder;
    AVStream* stream;
    AVPacket* packet;
    AVFrame* frame;
    public long Bytes { get; private set; }
    int ended;
    public bool Done => ended == inputs.Count;

    public ShareMixWriter(AVFormatContext* input, AVFormatContext* output, int game, int mic, long bitrate)
    {
        this.output = output;
        AVFilterInOut* sources = null;
        AVFilterInOut* dest = null;
        try
        {
            graph = ffmpeg.avfilter_graph_alloc();
            graph->nb_threads = 1;
            foreach (int index in new[] { game, mic })
            {
                var s = input->streams[index];
                var channel = new Channel { Clock = s->time_base, Decoder = SoundCodecs.OpenDecoder(s) };
                inputs.Add(index, channel);
                string label = "a" + inputs.Count;
                AVFilterContext* src = null;
                Check(ffmpeg.avfilter_graph_create_filter(&src, ffmpeg.avfilter_get_by_name("abuffer"), label,
                    SoundCodecs.BufferArgs(channel.Decoder, channel.Clock), null, graph), "Share audio input");
                channel.Source = src;
                var pad = ffmpeg.avfilter_inout_alloc();
                pad->name = ffmpeg.av_strdup(label);
                pad->filter_ctx = src;
                pad->next = sources;
                sources = pad;
            }
            AVFilterContext* end = null;
            Check(ffmpeg.avfilter_graph_create_filter(&end, ffmpeg.avfilter_get_by_name("abuffersink"), "out", null, null, graph), "Share audio output");
            sink = end;
            dest = ffmpeg.avfilter_inout_alloc();
            dest->name = ffmpeg.av_strdup("out");
            dest->filter_ctx = sink;
            const string align = "aresample=48000:async=1:first_pts=0";
            string text = $"[a1]{align}[game];[a2]{align}[mic];[game][mic]amix=inputs=2:normalize=0:duration=longest,{SoundCodecs.LimitedAac}[out]";
            Check(ffmpeg.avfilter_graph_parse_ptr(graph, text, &dest, &sources, null), "Share mix");
            Check(ffmpeg.avfilter_graph_config(graph, null), "Share mix");
            encoder = SoundCodecs.OpenAac(bitrate > 0 ? bitrate : 192_000);
            ffmpeg.av_buffersink_set_frame_size(sink, (uint)encoder->frame_size);
            stream = ffmpeg.avformat_new_stream(output, null);
            Check(ffmpeg.avcodec_parameters_from_context(stream->codecpar, encoder), "Share audio");
            stream->time_base = encoder->time_base;
            frame = ffmpeg.av_frame_alloc();
            packet = ffmpeg.av_packet_alloc();
        }
        catch { Dispose(); throw; }
        finally
        {
            ffmpeg.avfilter_inout_free(&sources);
            ffmpeg.avfilter_inout_free(&dest);
        }
    }

    public void Feed(AVPacket* p, double origin, double until, CancellationToken ct)
    {
        if (!inputs.TryGetValue(p->stream_index, out var ch) || ch.Done) return;
        if (p->pts != ffmpeg.AV_NOPTS_VALUE && p->pts * ffmpeg.av_q2d(ch.Clock) >= until)
        {
            Push(ch, null, origin, until, ct);
            return;
        }
        Push(ch, p, origin, until, ct);
    }

    public void Finish(double origin, double until, CancellationToken ct)
    {
        foreach (var ch in inputs.Values)
            if (!ch.Done) Push(ch, null, origin, until, ct);
        Write(null);
        if (Bytes == 0) throw new ShareException("No sound in selected tracks.", "share.err.tracks");
    }

    void Push(Channel ch, AVPacket* p, double origin, double until, CancellationToken ct)
    {
        Check(ffmpeg.avcodec_send_packet(ch.Decoder, p), "Reading selected audio");
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            int r = ffmpeg.avcodec_receive_frame(ch.Decoder, frame);
            if (r == ffmpeg.AVERROR_EOF || r == ffmpeg.AVERROR(ffmpeg.EAGAIN)) break;
            Check(r, "Decoding selected audio");
            long pts = frame->best_effort_timestamp;
            if (pts == ffmpeg.AV_NOPTS_VALUE) pts = frame->pts;
            double tick = ffmpeg.av_q2d(ch.Clock);
            double seconds = pts * tick;
            if (pts != ffmpeg.AV_NOPTS_VALUE && seconds >= origin && seconds < until)
            {
                frame->pts = pts - (long)Math.Round(origin / tick);
                Check(ffmpeg.av_buffersrc_add_frame(ch.Source, frame), "Feeding selected audio");
            }
            ffmpeg.av_frame_unref(frame);
        }
        if (p == null)
        {
            ch.Done = true;
            ended++;
            Check(ffmpeg.av_buffersrc_add_frame(ch.Source, null), "Ending selected audio");
        }
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            int r = ffmpeg.av_buffersink_get_frame(sink, frame);
            if (r == ffmpeg.AVERROR_EOF || r == ffmpeg.AVERROR(ffmpeg.EAGAIN)) break;
            Check(r, "Mixing selected audio");
            frame->pts = ffmpeg.av_rescale_q(frame->pts, ffmpeg.av_buffersink_get_time_base(sink), encoder->time_base);
            Write(frame);
            ffmpeg.av_frame_unref(frame);
        }
    }

    void Write(AVFrame* samples)
    {
        Check(ffmpeg.avcodec_send_frame(encoder, samples), "Encoding share audio");
        while (true)
        {
            int r = ffmpeg.avcodec_receive_packet(encoder, packet);
            if (r == ffmpeg.AVERROR_EOF || r == ffmpeg.AVERROR(ffmpeg.EAGAIN)) break;
            Check(r, "Encoding share audio");
            packet->stream_index = stream->index;
            ffmpeg.av_packet_rescale_ts(packet, encoder->time_base, stream->time_base);
            Bytes += packet->size;
            Check(ffmpeg.av_interleaved_write_frame(output, packet), "Writing share audio");
        }
    }

    public void Dispose()
    {
        foreach (var ch in inputs.Values)
        {
            var decoder = ch.Decoder;
            ffmpeg.avcodec_free_context(&decoder);
        }
        inputs.Clear();
        fixed (AVFilterGraph** p = &graph) ffmpeg.avfilter_graph_free(p);
        fixed (AVCodecContext** p = &encoder) ffmpeg.avcodec_free_context(p);
        fixed (AVFrame** p = &frame) ffmpeg.av_frame_free(p);
        fixed (AVPacket** p = &packet) ffmpeg.av_packet_free(p);
    }
}
