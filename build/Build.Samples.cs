using Fallout.Common;

namespace Lumyte.Build;

internal sealed partial class Build
{
    [Parameter("Independent balanced NativeAOT group: balanced-1 or balanced-2. Omit for all 15 scenarios.")]
    public string? AotGroup { get; set; }

    private void ValidateAotSelection()
    {
        if (AotGroup is not null && (Suite != "aot" || AotGroup is not ("balanced-1" or "balanced-2")))
        {
            throw new ArgumentException("--aot-group requires --suite aot and balanced-1 or balanced-2.");
        }
    }

    private Task TestAotAsync() => RunAotSamplesAsync();

    private async Task PublishWindowSampleAsync()
    {
        await DotNetAsync("publish", DocumentationRunnerProject, "-c", Configuration, "--no-build", "--no-restore",
            "-o", Path.Combine(ArtifactRoot, "single-window-sample")).ConfigureAwait(false);
    }

    private async Task RunSamplesAsync()
    {
        // Engine-free IPC fixture only; native CEF remains explicit opt-in.
        await RunManagedSampleAsync("features/development/cef-helper.md#workflow", "--selfcheck").ConfigureAwait(false);
        await RunManagedSampleAsync("features/ui/webview.md#workflow", "--selfcheck").ConfigureAwait(false);
        const string Audio = "tests/Audio/Lumyte.Resources.Audio.IntegrationTests";
        foreach (string? scenario in new[] { "--reload", null, "--recover", "--recover-stop" })
        {
            foreach (string[] mode in _invocationModes)
            {
                await RunManagedSampleAsync(Audio, scenario is null ? mode : [scenario, .. mode]).ConfigureAwait(false);
            }
        }

        await RunManagedSampleAsync(Audio, "--recover-start-cancel", "--host").ConfigureAwait(false);
        await RunManagedSampleAsync(Audio, "--recover-start-cancel", "--host", "--di").ConfigureAwait(false);
        foreach (string[] mode in _invocationModes)
        {
            await RunManagedSampleAsync("features/execution/README.md#workflow", mode).ConfigureAwait(false);
        }

        foreach (string project in new[]
        {
            "features/signals/async.md#async-lifetime", "features/pipelines/README.md#workflow",
            "features/composition/README.md#workflow", "features/resources/README.md#public-api", "features/diagnostics/README.md#workflow",
            "features/animation/README.md#timeline", "features/state-machines/README.md#connection", "features/animation/state-machine.md#state-machine",
            "features/ui/functions.md#workflow", "features/ui/layout.md#workflow",
        })
        {
            await RunManagedSampleAsync(project).ConfigureAwait(false);
        }

        Directory.CreateDirectory(ArtifactRoot);
        string settings = Path.Combine(ArtifactRoot, "sample-input-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            await RunManagedSampleAsync("features/input/README.md#workflow", settings).ConfigureAwait(false);
        }
        finally
        {
            File.Delete(settings);
        }

        await RunManagedSampleAsync("features/ui/collections.md#workflow", "tests/Graphics/Lumyte.Graphics.Text.Parley.Tests/Fonts/DejaVuSans.ttf").ConfigureAwait(false);
        await RunOpenAlSampleAsync("features/audio/openal.md#workflow").ConfigureAwait(false);
        string[][] openAlInvocations = [["--openal"], ["--openal", "--host"], ["--openal", "--reload"], ["--openal", "--host", "--reload"]];
        foreach (string[] arguments in openAlInvocations)
        {
            await RunOpenAlSampleAsync(Audio, arguments).ConfigureAwait(false);
        }

        foreach (string[] mode in _invocationModes)
        {
            await RunOpenAlSampleAsync("features/audio/execution.md#workflow", mode).ConfigureAwait(false);
        }
    }

    private const string DocumentationRunnerProject = "samples/Lumyte.Documentation.Runner";

    private sealed record AotSample(string Group, string Project, string Directory, string Executable, bool Strict, string[][] Modes, bool OpenAl = false, string? Id = null)
    {
        public string PublicationDirectory => Id is null ? Directory : "documentation-aot";
    }

    private static readonly string[][] _aotDefaultMode = [[]];
    private static readonly string[][] _aotHostModes = [[], ["--host"]];
    private static readonly string[][] _aotFontMode = [["tests/Graphics/Lumyte.Graphics.Text.Parley.Tests/Fonts/DejaVuSans.ttf"]];

    // Keep all legacy scenarios; documented samples share one strict AOT publication.
    private static AotSample[] AotSamples =>
    [
        new("balanced-1", DocumentationRunnerProject, "execution-aot", "Lumyte.Documentation.Runner", true, _invocationModes, Id: "features/execution/README.md#workflow"),
        new("balanced-2", DocumentationRunnerProject, "pipelines-aot", "Lumyte.Documentation.Runner", true, _aotDefaultMode, Id: "features/pipelines/README.md#workflow"),
        new("balanced-1", DocumentationRunnerProject, "signals-aot", "Lumyte.Documentation.Runner", true, _aotDefaultMode, Id: "features/signals/async.md#async-lifetime"),
        new("balanced-1", "tests/Core/Lumyte.Resources.AotSmoke", "resources-aot", "Lumyte.Resources.AotSmoke", false, _aotHostModes),
        new("balanced-1", "tests/Graphics/Lumyte.Resources.Graphics.AotSmoke", "resource-graphics-aot", "Lumyte.Resources.Graphics.AotSmoke", true, _aotHostModes),
        new("balanced-2", DocumentationRunnerProject, "ui-application-aot", "Lumyte.Documentation.Runner", true, _aotDefaultMode, Id: "features/ui/headless.md#workflow"),
        new("balanced-1", DocumentationRunnerProject, "ui-navigation-aot", "Lumyte.Documentation.Runner", true, _aotDefaultMode, Id: "features/ui/navigation.md#workflow"),
        new("balanced-2", DocumentationRunnerProject, "ui-layout-aot", "Lumyte.Documentation.Runner", true, _aotDefaultMode, Id: "features/ui/layout.md#workflow"),
        new("balanced-1", DocumentationRunnerProject, "ui-functions-aot", "Lumyte.Documentation.Runner", true, _aotDefaultMode, Id: "features/ui/functions.md#workflow"),
        new("balanced-1", DocumentationRunnerProject, "ui-media-aot", "Lumyte.Documentation.Runner", true, _aotFontMode, Id: "features/ui/media.md#workflow"),
        new("balanced-2", DocumentationRunnerProject, "ui-controls-aot", "Lumyte.Documentation.Runner", true, _aotFontMode, Id: "features/ui/controls.md#workflow"),
        new("balanced-2", DocumentationRunnerProject, "ui-collections-aot", "Lumyte.Documentation.Runner", true, _aotFontMode, Id: "features/ui/collections.md#workflow"),
        new("balanced-1", DocumentationRunnerProject, "ui-pages-aot", "Lumyte.Documentation.Runner", true, _aotDefaultMode, Id: "features/ui/pages.md#workflow"),
        new("balanced-2", DocumentationRunnerProject, "ui-transitions-aot", "Lumyte.Documentation.Runner", true, _aotDefaultMode, Id: "features/ui/transitions.md#workflow"),
        new("balanced-1", "tests/Audio/Lumyte.Resources.Audio.IntegrationTests", "resources-audio-aot", "Lumyte.Resources.Audio.IntegrationTests", true, _invocationModes, OpenAl: true),
    ];

    private async Task RunAotSamplesAsync()
    {
        ValidateAotSelection();
        var publications = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (AotSample sample in AotSamples.Where(sample => AotGroup is null || sample.Group == AotGroup))
        {
            if (!publications.TryGetValue(sample.PublicationDirectory, out string? executable))
            {
                executable = await PublishAotSampleAsync(sample.Project, sample.PublicationDirectory, sample.Executable, sample.Strict).ConfigureAwait(false);
                publications.Add(sample.PublicationDirectory, executable);
            }

            int invocation = 0;
            foreach (string[] mode in sample.Modes)
            {
                string log = sample.Directory + "-" + (invocation++).ToString(System.Globalization.CultureInfo.InvariantCulture);
                await CaptureValidationLogAsync(log + ".log", () => ToolAsync(executable, AotArguments(sample, mode))).ConfigureAwait(false);
                if (sample.OpenAl)
                {
                    await CaptureValidationLogAsync(log + "-openal.log", () => ToolWithEnvironmentAsync(executable, _openAlEnvironment, ["--openal", .. mode])).ConfigureAwait(false);
                }
            }
        }
    }

    private static string[] AotArguments(AotSample sample, string[] arguments)
        => sample.Id is null ? arguments : ["--id", sample.Id, .. arguments];

    private Task<string> RunManagedSampleAsync(string sample, params string[] arguments)
        => DotNetAsync(["run", "--project", sample.StartsWith("features/", StringComparison.Ordinal) ? DocumentationRunnerProject : sample,
            "-c", Configuration, "--no-build", "--no-restore", "--", .. sample.StartsWith("features/", StringComparison.Ordinal) ? new[] { "--id", sample } : [], .. arguments]);

    private Task<string> RunOpenAlSampleAsync(string project, params string[] arguments)
        => DotNetWithEnvironmentAsync(_openAlEnvironment, ["run", "--project", project.StartsWith("features/", StringComparison.Ordinal) ? DocumentationRunnerProject : project,
            "-c", Configuration, "--no-build", "--no-restore", "--", .. project.StartsWith("features/", StringComparison.Ordinal) ? new[] { "--id", project } : [], .. arguments]);

    private async Task<string> PublishAotSampleAsync(string project, string directory, string executable, bool strict)
    {
        string output = Path.Combine(ArtifactRoot, directory);
        string publishedExecutable = Path.Combine(output, executable + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
        if (NoBuild)
        {
            RequirePublishedFile(publishedExecutable, "aot");
            return publishedExecutable;
        }

        var arguments = new List<string> { "publish", project, "-c", Configuration, "-p:PublishAot=true", "-o", output };
        if (project == DocumentationRunnerProject)
        {
            arguments.Add("-p:LumyteSamplePlatform=Aot");
        }

        if (NoRestore)
        {
            arguments.Add("--no-restore");
        }

        if (strict)
        {
            arguments.AddRange(["-p:ILLinkTreatWarningsAsErrors=true", "-p:IlcTreatWarningsAsErrors=true"]);
        }

        await CaptureValidationLogAsync(directory + "-publish.log", () => DotNetAsync(arguments.ToArray())).ConfigureAwait(false);
        return Path.Combine(output, executable + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
    }

}
