using Lumyte.Audio.Abstractions;

namespace Lumyte.Documentation.Examples;

// The browser supplies a real backend after importing its module. The CPU
// scenarios can build and inspect the very same source PCM without speakers.
internal sealed class AudioPreview(SignalPreview preview)
{
    private readonly List<(string Label, IAudioClip Clip, IAudioVoice Voice)> _tracks = [];
    private readonly Dictionary<string, InputRange> _settings = [];
    private readonly Dictionary<string, Action<int>> _setters = [];
    private readonly List<string> _play = [];
    private Action<IAudioDevice>? _configure;
    private IAudioDevice? _device;

    internal void Connect(Action<IAudioDevice> configure) => _configure = configure;

    internal void Attach(IAudioDevice device)
    {
        _device = Keep(device);
        _configure!(device);
    }

    internal T Keep<T>(T resource)
        where T : IDisposable
    {
        preview.Own(resource);
        return resource;
    }

    internal IAudioVoice Track(string label, IAudioClip clip, IAudioVoice voice)
    {
        _tracks.Add((label, clip, Keep(voice)));
        return voice;
    }

    internal void PlayButton(string label, Action play)
    {
        _play.Add(label);
        preview.Button(label, play);
    }

    internal void Slider(string name, string label, int value, int max, Action<int> change)
    {
        _settings.Add(name, new(name, label, value, 0, max, 1));
        _setters.Add(name, change);
        change(value);
    }

    internal void Set(string name, int value)
    {
        InputRange range = _settings[name];
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, range.Max);
        _setters[name](value);
        _settings[name] = range with { Value = value };
    }

    internal async Task ResumeAsync()
    {
        // A denied autoplay request may stay pending rather than reject.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        await _device!.ResumeOutputAsync(timeout.Token);
    }

    internal void Silence()
    {
        foreach ((string Label, IAudioClip Clip, IAudioVoice Voice) track in _tracks)
        {
            track.Voice.Stop();
        }
    }

    internal AudioSnapshot Read()
    {
        IAudioDevice device = _device!;
        device.Update();
        return new(
            device.OutputState.ToString(),
            _play.ToArray(),
            _settings.Values.ToArray(),
            _tracks.Select(t => new AudioTrack(
                t.Label,
                t.Voice.State.ToString(),
                t.Voice.FramePosition,
                t.Clip.FrameCount,
                t.Clip.Format.SampleRate,
                t.Voice.Gain,
                t.Voice.Loop)).ToArray());
    }
}
