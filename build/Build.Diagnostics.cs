using Fallout.Common;

namespace Lumyte.Build;

internal sealed partial class Build
{
    [Parameter("Repository whose successful diagnostic gallery artifacts are collected.")]
    public string? GalleryRepository { get; set; }

    private async Task TestDiagnosticsProcessesAsync()
    {
        string published = Path.Combine(ArtifactRoot, "diagnostics-communication", "published");
        foreach ((string Project, string Folder) entry in new[] { ("src/Diagnostics/Lumyte.Diagnostics.Server", "DiagnosticsServer"), (DocumentationRunnerProject, "DocumentationRunner") })
        {
            string destination = Path.Combine(published, entry.Folder);
            await CachedProjectDistributionAsync(entry.Project, "publish-diagnostics-process", ["publish", entry.Project, "-c", Configuration, "-o", destination], destination, invocationNoBuild: true).ConfigureAwait(false);
        }
        await PythonAsync("tools/diagnostics/communication-smoke.py", "--dotnet", DotNetExecutable,
            "--configuration", Configuration, "--published-root", published, "--output", Path.Combine(ArtifactRoot, "test-results", "diagnostics-communication", "processes")).ConfigureAwait(false);
    }

    private async Task TestDiagnosticsUiAsync()
    {
        string output = Path.Combine(ArtifactRoot, "diagnostics-ui-server");
        await CachedProjectDistributionAsync("src/Diagnostics/Lumyte.Diagnostics.Server", "publish-diagnostics-ui",
            ["publish", "src/Diagnostics/Lumyte.Diagnostics.Server", "-c", Configuration, "-o", output], output, invocationNoBuild: true).ConfigureAwait(false);
        await ToolWithEnvironmentAsync(NodeExecutable, new Dictionary<string, string?>
        {
            ["DOTNET"] = DotNetExecutable,
            ["LUMYTE_CONFIGURATION"] = Configuration,
        }, "tools/diagnostics/verify-browser.mjs").ConfigureAwait(false);
    }

    private async Task GenerateDiagnosticGalleryAsync()
    {
        await NodeAsync("tools/diagnostics/generate-gallery.test.mjs").ConfigureAwait(false);
        await NodeAsync("tools/diagnostics/assemble-gallery-site.test.mjs").ConfigureAwait(false);
        await PythonAsync("-m", "unittest", "discover", "-s", "tools/diagnostics", "-p", "test_collect_gallery_artifacts.py").ConfigureAwait(false);
        await NodeAsync("tools/diagnostics/generate-gallery.mjs", Path.Combine(ArtifactRoot, "test-results", "diagnostics-ui"),
            Path.Combine(ArtifactRoot, "diagnostics-gallery")).ConfigureAwait(false);
    }

    private Target DiagnosticPreviews => definition => definition
        .Executes(async () =>
        {
            string repository = GalleryRepository ?? Environment.GetEnvironmentVariable("GITHUB_REPOSITORY")
                ?? throw new ArgumentException("DiagnosticPreviews requires --gallery-repository or GITHUB_REPOSITORY.");
            string input = Path.Combine(ArtifactRoot, "diagnostics-incoming");
            await PythonAsync("tools/diagnostics/collect-gallery-artifacts.py", "--repository", repository, "--output", input).ConfigureAwait(false);
            await NodeAsync("tools/diagnostics/assemble-gallery-site.mjs", Path.Combine(input, "catalog.json"),
                Path.Combine(ArtifactRoot, "diagnostics-site")).ConfigureAwait(false);
        });

}
