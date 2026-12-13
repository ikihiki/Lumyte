using Fallout.Common;

namespace Lumyte.Build;

internal sealed partial class Build
{
    // The validation task owns its executable identity; scoped compilation consumes
    // this same root instead of maintaining an independent auxiliary project list.
    private const string PipelineValidationProject = "samples/Lumyte.Graphics.DeviceCaps.Sample/Lumyte.Graphics.DeviceCaps.Sample.csproj";

    private static readonly string[][] _invocationModes = [[], ["--di"], ["--host"], ["--host", "--di"]];
    private static readonly IReadOnlyDictionary<string, string?> _openAlEnvironment = new Dictionary<string, string?> { ["ALSOFT_DRIVERS"] = "null" };
    private static readonly IReadOnlyDictionary<string, string?> _isolatedPythonEnvironment = new Dictionary<string, string?>
    {
        ["PYTHONHOME"] = null,
        ["PYTHONPATH"] = null,
        ["PYTHONNOUSERSITE"] = "1",
    };

    private async Task TestSignalsAsync()
    {
        await DotNetAsync("test", "tests/Core/Lumyte.Signals.Tests", "-c", Configuration, "--no-build", "--no-restore").ConfigureAwait(false);
        await DotNetAsync("run", "--project", "samples/Lumyte.Signals.Sample", "-c", Configuration, "--no-build", "--no-restore").ConfigureAwait(false);
        await DotNetAsync("test", "tests/Core/Lumyte.Signals.Benchmarks.Tests", "-c", Configuration, "--no-build", "--no-restore").ConfigureAwait(false);
        await DotNetAsync("run", "--project", "samples/Lumyte.UI.Functions.Sample", "-c", Configuration, "--no-build", "--no-restore").ConfigureAwait(false);
    }

    private Target BenchmarkSignals => definition => definition
        .DependsOn(Compile)
        .Executes(async () =>
        {
            await TestSignalsAsync().ConfigureAwait(false);
            await DotNetAsync("run", "--project", "benchmarks/Core/Lumyte.Signals.Benchmark", "-c", Configuration, "--no-build", "--no-restore",
                "--", "--filter", "*", "--artifacts", Path.Combine(ArtifactRoot, "signals-benchmarks")).ConfigureAwait(false);
        });

    private async Task TestTextAsync()
    {
        foreach (string project in new[] { "tests/Graphics/Lumyte.Graphics.Text.Tests", "tests/Graphics/Lumyte.Graphics.Text.Parley.Tests" })
        {
            await DotNetAsync("test", project, "-c", Configuration, "--no-build", "--no-restore").ConfigureAwait(false);
        }
    }

    private async Task PipelineValidationAsync()
    {
        string[] arguments = TestRuntimeDirectory is null
            ? ["run", "--project", Path.GetDirectoryName(PipelineValidationProject)!, "-c", Configuration, "--no-build", "--no-restore", "--", "vulkan", "pipeline-benchmark"]
            : [Path.Combine(Path.GetFullPath(TestRuntimeDirectory, RepositoryDirectory), Path.GetFileNameWithoutExtension(PipelineValidationProject) + ".dll"), "vulkan", "pipeline-benchmark"];
        await CaptureValidationLogAsync("vulkan-pipeline-benchmark.jsonl", () => DotNetAsync(arguments)).ConfigureAwait(false);
    }

    private async Task TestWindowingAsync()
    {
        if (!OperatingSystem.IsLinux())
        {
            throw new PlatformNotSupportedException("The native X11 test target requires Linux and xvfb-run.");
        }

        await ToolAsync("xvfb-run", "-a", DotNetExecutable, "test", "tests/Platform/Lumyte.Platform.Tests", "-c", Configuration,
            "--no-build", "--no-restore", "--filter", "FullyQualifiedName~LinuxNativeTests", "--logger", "trx",
            "--results-directory", Path.Combine(ArtifactRoot, "test-results", "x11")).ConfigureAwait(false);
    }

    // Test --suite aot routes here; the original sample runner remains available
    // for developer publish-and-run behavior when --no-build is absent.
    private async Task TestPublishedAotAsync()
    {
        ValidateAotSelection();
        if (!NoBuild)
        {
            await RunAotSamplesAsync().ConfigureAwait(false);
            return;
        }

        AotSample[] selected = AotSamples.Where(sample => AotGroup is null || sample.Group == AotGroup).ToArray();
        // Fail before executing any sample when an artifact download is incomplete.
        foreach (AotSample sample in selected)
        {
            RequireAotPublication(sample);
        }

        foreach (AotSample sample in selected)
        {
            string executable = RequireAotPublication(sample);
            int invocation = 0;
            foreach (string[] mode in sample.Modes)
            {
                string log = sample.Directory + "-" + (invocation++).ToString(System.Globalization.CultureInfo.InvariantCulture);
                await CaptureValidationLogAsync(log + ".log", () => ToolAsync(executable, mode)).ConfigureAwait(false);
                if (sample.OpenAl)
                {
                    await CaptureValidationLogAsync(log + "-openal.log", () => ToolWithEnvironmentAsync(executable, _openAlEnvironment, ["--openal", .. mode])).ConfigureAwait(false);
                }
            }
        }
    }

    private async Task CaptureValidationLogAsync(string name, Func<Task<string>> action)
    {
        string path = Path.Combine(ArtifactRoot, "test-results", name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            await File.WriteAllTextAsync(path, await action().ConfigureAwait(false)).ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            await File.WriteAllTextAsync(path, exception.ToString()).ConfigureAwait(false);
            throw;
        }
    }
}
