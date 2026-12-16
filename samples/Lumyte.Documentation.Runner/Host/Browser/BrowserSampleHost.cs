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
        string? kind = global::Lumyte.Documentation.Examples.SampleProgramCatalog.PreviewKind(key);
        if (kind == "signals")
        {
            Lumyte.Documentation.Signals.Browser.Program.Start();
            return;
        }

        if (kind == "drawing2d")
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
