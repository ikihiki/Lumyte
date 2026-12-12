using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using Lumyte.Documentation.Examples;

namespace Lumyte.Documentation.Signals.Browser;

[SupportedOSPlatform("browser")]
internal static partial class Program
{
    private static SignalPreview? _example;

    [JSExport]
    internal static string Snapshot()
    {
        SignalPreview example = _example ?? throw new ObjectDisposedException(nameof(Program));
        var state = new SignalBrowserState(
            new Dictionary<string, string>(example.Values),
            example.Actions.Select(action => new SignalActionInfo(action.Id, action.Label)).ToArray(),
            example.Log);
        return JsonSerializer.Serialize(state, SignalBrowserJsonContext.Default.SignalBrowserState);
    }

    [JSExport]
    internal static string Invoke(string id)
    {
        (_example ?? throw new ObjectDisposedException(nameof(Program))).Invoke(id);
        return Snapshot();
    }

    [JSExport]
    internal static void Stop()
    {
        _example?.Dispose();
        _example = null;
    }

    internal static void Start()
    {
        string key = JSHost.GlobalThis.GetPropertyAsString("lumyteDocumentationKey") ?? throw new InvalidOperationException("No example key supplied.");
        _example = SignalPreviewCatalog.Create(key);
    }
}
