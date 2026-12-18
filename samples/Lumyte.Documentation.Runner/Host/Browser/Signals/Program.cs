using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using Lumyte.Audio.Browser;
using Lumyte.Documentation.Examples;

namespace Lumyte.Documentation.Signals.Browser;

[SupportedOSPlatform("browser")]
internal static partial class Program
{
    private static readonly Dictionary<int, SignalPreview> _sessions = [];

    [JSExport]
    internal static bool Open(int id, string key)
    {
        SignalPreview example = SignalPreviewCatalog.Create(key);
        _sessions.Add(id, example);
        return example.ActiveAudio is not null;
    }

    [JSExport]
    internal static async Task AttachAudioAsync(int id, string module)
    {
        AudioPreview audio = _sessions[id].Audio;
        WebAudioDevice device = await WebAudioDevice.CreateAsync(module);
        if (_sessions.TryGetValue(id, out SignalPreview? example) && example.ActiveAudio == audio)
        {
            audio.Attach(device);
        }
        else
        {
            device.Dispose();
        }
    }

    [JSExport]
    internal static Task ResumeAudioAsync(int id) => _sessions[id].Audio.ResumeAsync();

    [JSExport]
    internal static string SetAudio(int id, string name, int value)
    {
        _sessions[id].Audio.Set(name, value);
        return Snapshot(id);
    }

    [JSExport]
    internal static string Silence(int id)
    {
        _sessions[id].Audio.Silence();
        return Snapshot(id);
    }

    [JSExport]
    internal static string Snapshot(int id)
    {
        SignalPreview example = _sessions[id];
        AudioSnapshot? audio = example.ActiveAudio?.Read();
        var state = new SignalBrowserState(
            new Dictionary<string, string>(example.Values),
            example.Actions.Select(action => new SignalActionInfo(action.Id, action.Label)).ToArray(),
            example.Log,
            example.ActiveInput?.Controls,
            example.ActiveInput?.Range,
            example.ActiveInput?.Axes,
            example.ActiveInput?.Toggle,
            audio);
        return JsonSerializer.Serialize(state, SignalBrowserJsonContext.Default.SignalBrowserState);
    }

    [JSExport]
    internal static string Invoke(int id, string action)
    {
        _sessions[id].Invoke(action);
        return Snapshot(id);
    }

    [JSExport]
    internal static string Input(int id, string code, double x, double y, double elapsed, int contact, double pressure)
    {
        _sessions[id].Input.Send(code, x, y, elapsed, contact, pressure);
        return Snapshot(id);
    }

    [JSExport]
    internal static void Stop(int id)
    {
        if (_sessions.Remove(id, out SignalPreview? example))
        {
            example.Dispose();
        }
    }
}
