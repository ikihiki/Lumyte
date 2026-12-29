namespace Lumyte.Build;

internal sealed partial class Build
{
    private sealed record BrowserPublication(string Case, string Page, string Verifier, string Log);

    // One Wasm runtime, eight independent checks covering all seven API cases.
    private static readonly BrowserPublication[] _browserPublications =
    [
        new("graphics", "graphics/browser/index.html", "tools/graphics/verify-browser.mjs", "browser-webgpu.log"),
        new("text", "graphics/text-browser/index.html", "tools/docs/browser-tests/cases/text.mjs", "browser-text-webgpu.log"),
        new("ui-application", "ui/application-browser/index.html", "tools/docs/browser-tests/cases/ui-application.mjs", "browser-ui-application.log"),
        new("ui-navigation", "ui/navigation-browser/index.html", "tools/docs/browser-tests/cases/ui-navigation.mjs", "browser-ui-navigation.log"),
        new("ui-pages", "ui/pages-browser/index.html", "tools/docs/browser-tests/cases/ui-pages.mjs", "browser-ui-pages.log"),
        new("ui-transitions", "ui/transitions-browser/index.html", "tools/docs/browser-tests/cases/ui-transitions.mjs", "browser-ui-transitions.log"),
        new("audio", "audio/execution-browser/index.html", "tools/audio/verify_browser.py", "browser-audio-execution.log"),
        new("audio", "audio/browser/index.html", "tools/audio/verify_browser.py", "browser-audio.log"),
    ];

    private bool _documentationBrowserPublished;

    private async Task PublishBrowserAsync()
    {
        if (!NoBuild && !_documentationBrowserPublished)
        {
            await InstallWasmToolsAsync().ConfigureAwait(false);
            var arguments = new List<string> { "publish", DocumentationRunnerProject, "-c", Configuration,
                "-p:LumyteSamplePlatform=Browser", "-o", Path.Combine(ArtifactRoot, "browser", "documentation") };
            if (NoRestore)
            {
                arguments.Add("--no-restore");
            }

            await CachedProjectDistributionAsync(DocumentationRunnerProject, "publish-browser", arguments,
                Path.Combine(ArtifactRoot, "browser", "documentation"),
                new Dictionary<string, string> { ["LumyteSamplePlatform"] = "Browser" }).ConfigureAwait(false);
            _documentationBrowserPublished = true;
        }

        foreach (BrowserPublication publication in _browserPublications)
        {
            RequireBrowserPublication(publication);
        }
    }

    private async Task<string> PrepareBrowserPublicationAsync(BrowserPublication publication)
    {
        await PublishBrowserAsync().ConfigureAwait(false);
        return RequireBrowserPublication(publication);
    }

    private string RequireBrowserPublication(BrowserPublication publication)
    {
        string root = Path.Combine(ArtifactRoot, "browser", "documentation", "wwwroot");
        RequirePublishedFile(Path.Combine(root, publication.Page), "browser");
        string framework = Path.Combine(root, "_framework");
        if (!Directory.Exists(framework) || !Directory.EnumerateFiles(framework, "*.wasm", SearchOption.AllDirectories).Any())
        {
            throw new FileNotFoundException($"Missing browser WASM payload in {framework}. Run PublishBrowser before browser tests --no-build.");
        }

        return root;
    }

    // PublishAot publishes every project exactly once, independent
    // of consumer group selection. All producer publications are strict.
    private async Task PublishAotAsync()
    {
        foreach (AotSample sample in AotSamples.DistinctBy(sample => sample.PublicationDirectory))
        {
            if (!NoBuild)
            {
                await PublishAotSampleAsync(sample.Project, sample.PublicationDirectory, sample.Executable, strict: true).ConfigureAwait(false);
            }

            RequireAotPublication(sample);
        }
    }

    private string RequireAotPublication(AotSample sample)
    {
        string executable = Path.Combine(ArtifactRoot, sample.PublicationDirectory, sample.Executable + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        RequirePublishedFile(executable, "aot");
        return executable;
    }

    private static void RequirePublishedFile(string path, string kind)
    {
        if (!File.Exists(path) || new FileInfo(path).Length == 0)
        {
            throw new FileNotFoundException($"Missing or empty published artifact {path}. Run the corresponding Publish target before testing --no-build.", path);
        }
    }
}
