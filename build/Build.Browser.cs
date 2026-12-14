using Fallout.Common;

namespace Lumyte.Build;

internal sealed partial class Build
{
    private static readonly string[] _browserCases = ["graphics", "text", "ui-application", "ui-navigation", "ui-pages", "ui-transitions", "audio"];

    private Target SetupWasm => definition => definition.Executes(async () =>
    {
        if (!NoBuild)
        {
            await InstallWasmToolsAsync().ConfigureAwait(false);
        }
    });

    private Target TestBrowser => definition => definition.DependsOn(TestBrowserGraphics, TestBrowserAudio);

    private Target TestBrowserSamples => definition => definition.DependsOn(TestBrowserText, TestBrowserUiApplication, TestBrowserUiNavigation, TestBrowserUiPages, TestBrowserUiTransitions);

    private Target TestBrowserGraphics => definition => definition.DependsOn(SetupWasm).Executes(() => TestWasmAsync("graphics"));

    private Target TestBrowserText => definition => definition.DependsOn(SetupWasm).Executes(() => TestWasmAsync("text"));

    private Target TestBrowserUiApplication => definition => definition.DependsOn(SetupWasm).Executes(() => TestWasmAsync("ui-application"));

    private Target TestBrowserUiNavigation => definition => definition.DependsOn(SetupWasm).Executes(() => TestWasmAsync("ui-navigation"));

    private Target TestBrowserUiPages => definition => definition.DependsOn(SetupWasm).Executes(() => TestWasmAsync("ui-pages"));

    private Target TestBrowserUiTransitions => definition => definition.DependsOn(SetupWasm).Executes(() => TestWasmAsync("ui-transitions"));

    private Target TestBrowserAudio => definition => definition.DependsOn(SetupWasm).Executes(() => TestWasmAsync("audio"));

    private async Task TestWasmAsync(string selectedCase)
    {
        foreach (string browserCase in _browserCases.Where(value => value == selectedCase))
        {
            if (browserCase == "audio")
            {
                await TestBrowserAudioAsync().ConfigureAwait(false);
                continue;
            }

            BrowserPublication publication = _browserPublications.Single(value => value.Case == browserCase);
            string verifier = publication.Verifier;
            string log = publication.Log;
            string root = await PrepareBrowserPublicationAsync(publication).ConfigureAwait(false);
            await CaptureValidationLogAsync(log, () => NodeAsync(verifier, root, "--entry-page", publication.Page)).ConfigureAwait(false);
            if (browserCase == "ui-transitions")
            {
                await CaptureValidationLogAsync("browser-ui-transitions-sequential.log", () => NodeAsync(verifier, root, "--entry-page", publication.Page, "--sequential")).ConfigureAwait(false);
                await CaptureValidationLogAsync("browser-ui-transitions-live.log", () => NodeAsync(verifier, root, "--entry-page", publication.Page, "--same-content")).ConfigureAwait(false);
            }
        }
    }

    private async Task TestBrowserContractsAsync()
    {
        string[] setupContracts = OperatingSystem.IsLinux() ? ["tools/setup/ci-apt.test.mjs", "tools/setup/install-ci-runtime.test.mjs"] : [];
        await NodeAsync(["--test", .. setupContracts, "tools/diagnostics/browser-startup.test.mjs", "tools/graphics/browser-gpu.test.mjs", "tools/graphics/browser-gpu-trace.test.mjs", "tools/graphics/browser-capture-trace.test.mjs", "tools/graphics/browser-flight-recorder.test.mjs", "tools/graphics/browser-process-recorder.test.mjs", "tools/graphics/browser-known-timeout.test.mjs", "tools/graphics/browser-timeout-quarantine.test.mjs"]).ConfigureAwait(false);
        await NodeAsync("--test", "tests/Graphics/Lumyte.Graphics.Hosting.Tests/browser-device-loss.test.mjs").ConfigureAwait(false);
        await NodeAsync("--test", "tests/Audio/browser-audio.test.mjs").ConfigureAwait(false);
        await NodeAsync("--test", "tests/Platform/browser-windowing.test.mjs").ConfigureAwait(false);
    }

    private async Task TestBrowserAudioAsync()
    {
        if (NoBuild)
        {
            foreach (BrowserPublication publication in _browserPublications.Where(value => value.Case == "audio"))
            {
                RequireBrowserPublication(publication);
            }
        }

        string environment = Path.Combine(ArtifactRoot, "build-tools", "audio-playwright");
        string python = OperatingSystem.IsWindows() ? Path.Combine(environment, "Scripts", "python.exe") : Path.Combine(environment, "bin", "python");
        if (!File.Exists(python))
        {
            await PythonAsync("-m", "venv", environment).ConfigureAwait(false);
        }

        await ToolWithEnvironmentAsync(python, _isolatedPythonEnvironment, "-m", "pip", "install", "--disable-pip-version-check", "playwright==1.58.0").ConfigureAwait(false);
        foreach (BrowserPublication publication in _browserPublications.Where(value => value.Case == "audio"))
        {
            string root = await PrepareBrowserPublicationAsync(publication).ConfigureAwait(false);
            string log = publication.Log;
            var arguments = new List<string> { "tools/audio/verify_browser.py", root, "--entry-page", publication.Page };
            if (Environment.GetEnvironmentVariable("CHROME") is string chrome && !string.IsNullOrWhiteSpace(chrome))
            {
                arguments.AddRange(["--chromium", chrome]);
            }

            await CaptureValidationLogAsync(log, () => ToolWithEnvironmentAsync(python, _isolatedPythonEnvironment, arguments.ToArray())).ConfigureAwait(false);
        }
    }

}
