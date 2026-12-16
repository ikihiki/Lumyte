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

        // Inline previews use per-session JS exports, not the process-wide Main.
        int exitCode = await global::Lumyte.Documentation.Examples.SampleProgramCatalog.RunAsync(key, arguments);
        if (exitCode != 0)
        {
            throw new InvalidOperationException("Browser sample failed: " + exitCode);
        }
    }
}
