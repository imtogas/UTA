using UTA.App;
using UTA.Engine.Share;

namespace UTA.Ui;

public sealed partial class ShareViewModel
{
    public sealed record AudioOption(string Label, ShareAudio? Tracks);
    public IReadOnlyList<AudioOption> AudioOptions { get; private set; } = [];
    public bool HasAudioOptions => AudioOptions.Count > 1;
    public bool CanChooseAudio => CanEdit && !IsBusy && !_clipCopying && !ShowingPhone;
    AudioOption? _audioOption;
    ShareAudio? SelectedAudio => _audioOption?.Tracks;

    void SetupAudioOptions(MediaInfo info)
    {
        if (ShareAudio.Find(info) is not { } tracks) return;
        var options = new List<AudioOption>
        {
            new(Text.Get("share.audioAll"), null),
            new(Text.Get("share.audioGame"), tracks with { Mic = null })
        };
        if (tracks.Mic != null) options.Add(new(Text.Get("share.audioMic"), tracks));
        AudioOptions = options;
        _audioOption = options[0];
    }

    public AudioOption? SelectedAudioOption
    {
        get => _audioOption;
        set
        {
            if (value == null || value == _audioOption || !AudioOptions.Contains(value)) return;
            if (!CanChooseAudio) { Raise(nameof(SelectedAudioOption)); return; }
            StopPlayback();
            _audioOption = value;
            _prepared = null;
            _result = null;
            _link = null;
            _linkPending = _linkCopied = false;
            _outcome = null;
            _clipCopied = false;
            Edited();
        }
    }
}
