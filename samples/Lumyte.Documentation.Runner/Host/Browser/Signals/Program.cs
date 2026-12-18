using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using Lumyte.Documentation.Examples;

namespace Lumyte.Documentation.Signals.Browser;

[SupportedOSPlatform("browser")]
internal static partial class Program
{
    private static readonly Dictionary<int, SignalPreview> _sessions = [];

    [JSExport]
    internal static void Open(int id, string key) => _sessions.Add(id, SignalPreviewCatalog.Create(key));

    [JSExport]
    internal static string Snapshot(int id)
    {
        SignalPreview example = _sessions[id];
        var state = new SignalBrowserState(
            new Dictionary<string, string>(example.Values),
            example.Actions.Select(action => new SignalActionInfo(action.Id, action.Label)).ToArray(),
            example.Log,
            example.ActiveInput?.Controls,
            example.ActiveInput?.Range,
            example.ActiveInput?.Axes,
            example.ActiveInput?.Toggle);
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
