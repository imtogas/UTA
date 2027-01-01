using FFmpeg.AutoGen;
using System.Runtime.InteropServices;
using UTA.Engine.Audio;

namespace UTA.Engine.Share;

// Null keeps the normal mix. Only trust names in this recording, never today's device order.
public sealed record ShareAudio(int Game, int? Mic = null)
{
    public static ShareAudio? Find(MediaInfo info) => Find(info.AudioNames ?? [], info.AudioStreams);

    static ShareAudio? Find(IReadOnlyList<string> names, int count)
    {
        if (count < 2 || names.Count != count || !names[0].Equals("Mix", StringComparison.OrdinalIgnoreCase))
            return null;
        int? Unique(params string[] labels)
        {
            int? found = null;
            for (int i = 1; i < count; i++)
            {
                string name = names[i].Trim();
                // MP4 handler names can end partway through the device name.
                if (name.Contains('+') || !labels.Any(label => name.Equals(label, StringComparison.OrdinalIgnoreCase)
                    || name.StartsWith(label + " (", StringComparison.OrdinalIgnoreCase))) continue;
                if (found != null) return null;
                found = i;
            }
            return found;
        }
        return Unique(TrackLayout.FileName(TrackRole.Game)) is int game
            ? new(game, Unique(TrackLayout.FileName(TrackRole.Microphone), "Mic")) : null;
    }

    internal unsafe (int Game, int? Mic) Resolve(AVFormatContext* input)
    {
        List<int> streams = [];
        List<string> names = [];
        for (int i = 0; i < input->nb_streams; i++)
        {
            var stream = input->streams[i];
            if (stream->codecpar->codec_type != AVMediaType.AVMEDIA_TYPE_AUDIO) continue;
            streams.Add(i);
            var name = ffmpeg.av_dict_get(stream->metadata, "handler_name", null, 0);
            names.Add(name == null ? "" : Marshal.PtrToStringUTF8((IntPtr)name->value) ?? "");
        }
        var actual = Find(names, streams.Count);
        if (actual == null || actual.Game != Game || Mic != null && Mic != actual.Mic)
            throw new ShareException("Selected audio tracks are no longer available.", "share.err.tracks");
        return (streams[Game], Mic is int m ? streams[m] : null);
    }

    internal TrackMix Preview => Mic is int m ? new([Game, m], [1, 1]) : new([Game], [1]);
}
