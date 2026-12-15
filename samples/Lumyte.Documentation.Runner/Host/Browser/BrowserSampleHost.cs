using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Lumyte.Documentation.Runner;

/// <summary>Dispatches interactive documentation through the single browser assembly.</summary>
[SupportedOSPlatform("browser")]
internal static class BrowserSampleHost
{
    internal static async Task StartAsync(string[] arguments)
    {
        string key = JSHost.GlobalThis.GetPropertyAsString("lumyteDocumentationKey")
            ?? throw new ArgumentException("No documented sample ID supplied.");
        if (key.StartsWith("features/signals/", StringComparison.Ordinal))
        {
            Lumyte.Documentation.Signals.Browser.Program.Start();
            return;
        }

        if (key.StartsWith("features/graphics/drawing2d/", StringComparison.Ordinal)
            || key.StartsWith("features/ui/charts/", StringComparison.Ordinal))
        {
            await Lumyte.Documentation.Drawing2D.Browser.Program.StartAsync();
            return;
        }

        int exitCode = await global::Lumyte.Documentation.Examples.SampleProgramCatalog.RunAsync(key, arguments);
        if (exitCode != 0)
        {
            throw new InvalidOperationException("Browser sample failed: " + exitCode);
        }
    }
}
