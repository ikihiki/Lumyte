using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Fallout.Common;

namespace Lumyte.Build;

[ConsoleHelp(Priority = 6)]
internal sealed partial class Build : FalloutBuild
{
    [Parameter("Solution to restore, compile and test.")]
    public string Solution { get; set; } = "Lumyte.slnx";

    [Parameter("Build configuration shared by repository targets.")]
    public string Configuration { get; set; } = "Release";

    [Parameter("Optional project for restore, compile, test, pack or publish.")]
    public string? Project { get; set; }

    [Parameter("Optional target runtime identifier.")]
    public string? Runtime { get; set; }

    [Parameter("Skip compilation and use existing outputs.")]
    public bool NoBuild { get; set; }

    [Parameter("Skip NuGet restoration.")]
    public bool NoRestore { get; set; }

    [Parameter("Exclude Parley packaging until native assets from all supported RIDs have been collected.")]
    public bool SkipParleyPackage { get; set; }

    [Parameter("Exclude Wgpu packaging until corrected native assets from all supported RIDs have been collected.")]
    public bool SkipWgpuPackage { get; set; }

    [Parameter("Build and package only projects supported by the current host OS.")]
    public bool HostOnly { get; set; }

    [Parameter("Explicit dotnet executable for child build commands.")]
    public string? DotnetPath { get; set; }

    [Parameter("Repository root when an isolated native worker uses a separate Fallout state directory.")]
    public string? RepositoryRoot { get; set; }

    private string RepositoryDirectory => Path.GetFullPath(RepositoryRoot ?? RootDirectory);

    private string ArtifactRoot => Path.Combine(RootDirectory, "artifacts");

    private string DotNetExecutable => DotnetPath
        ?? Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")
        ?? Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));

    private string NodeExecutable => Node ?? FindExecutable("node");

    private Target Compile => definition => definition.Executes(() => CompileAsync());

    private Target PublishBrowser => definition => definition.Executes(() => BuildPlanFile is null ? PublishBrowserAsync() : RunPlanPhaseAsync(Planning.ActionKind.Publish, "Browser"));

    private Target PublishAot => definition => definition.Executes(() => BuildPlanFile is null ? PublishAotAsync() : RunPlanPhaseAsync(Planning.ActionKind.Publish, "Aot"));

    private async Task RestoreAsync(string? buildInput = null)
    {
        if (BuildPlanFile is not null)
        {
            throw new ArgumentException("Legacy restore cannot consume a saved plan. Use a plan-aware target.");
        }

        if (NoRestore)
        {
            return;
        }

        var arguments = new List<string> { "restore", buildInput ?? Project ?? BuildSolution };
        if (HostOnly)
        {
            arguments.Add("-p:ShouldUnsetParentConfigurationAndPlatform=false");
        }

        if (Runtime is not null)
        {
            arguments.AddRange(["--runtime", Runtime]);
        }

        await DotNetAsync(arguments.ToArray()).ConfigureAwait(false);
        if (Project is null)
        {
            // NuGet deduplicates solution references by project path, so the
            // Helper role needs its own restore beside the Native runner role.
            var helperArguments = new List<string> { "restore", DocumentationRunnerProject, "-p:LumyteSamplePlatform=Helper" };
            if (Runtime is not null)
            {
                helperArguments.AddRange(["--runtime", Runtime]);
            }

            await DotNetAsync(helperArguments.ToArray()).ConfigureAwait(false);
        }
    }

    private async Task CompileAsync()
    {
        if (BuildPlanFile is not null)
        {
            throw new ArgumentException("Use CompileAffected to execute a saved build plan.");
        }

        if (NoBuild)
        {
            return;
        }

        await RestoreAsync().ConfigureAwait(false);
        var arguments = new List<string> { "build", Project ?? BuildSolution, "--configuration", Configuration, "--no-restore" };
        if (HostOnly)
        {
            // A host projection can omit platform-specific roots that shared
            // projects still reference. Keep SDK-owned dependencies in the
            // same configuration rather than silently falling back to Debug.
            arguments.Add("-p:ShouldUnsetParentConfigurationAndPlatform=false");
        }

        if (Runtime is not null)
        {
            arguments.AddRange(["--runtime", Runtime]);
        }

        await DotNetAsync(arguments.ToArray()).ConfigureAwait(false);
    }

    private Target Clean => definition => definition
        .Executes(async () =>
        {
            await DotNetAsync("clean", Project ?? BuildSolution, "--configuration", Configuration).ConfigureAwait(false);
        });

    private Target Publish => definition => definition
        .Executes(async () =>
        {
            if (BuildPlanFile is not null)
            {
                await RunPlanPhaseAsync(Planning.ActionKind.Publish).ConfigureAwait(false);
                return;
            }

            if (!NoBuild && (Project is null || Project.Contains("Browser", StringComparison.Ordinal)))
            {
                await InstallWasmToolsAsync().ConfigureAwait(false);
            }

            var arguments = new List<string> { "publish", Project ?? DocumentationRunnerProject, "--configuration", Configuration };
            if (Project is null)
            {
                arguments.Add("-p:LumyteSamplePlatform=Browser");
            }

            if (NoBuild)
            {
                arguments.Add("--no-build");
            }

            if (NoRestore)
            {
                arguments.Add("--no-restore");
            }

            if (Runtime is not null)
            {
                arguments.AddRange(["--runtime", Runtime]);
            }

            if (Output is not null)
            {
                arguments.AddRange(["--output", Path.GetFullPath(Output)]);
            }

            await DotNetAsync(arguments.ToArray()).ConfigureAwait(false);
        });

    public static int Main()
    {
        try
        {
            ValidatePlanCommandLine();
            return Execute<Build>(build => build.Compile);
        }
        catch (ArgumentException error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }

    private bool _preinstalledWasmVerified;
    private bool _wasmToolsPrepared;

    private async Task InstallWasmToolsAsync()
    {
        if (_wasmToolsPrepared)
        {
            return;
        }

        using var global = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(RootDirectory, "global.json")).ConfigureAwait(false));
        string version = global.RootElement.GetProperty("sdk").GetProperty("version").GetString()!;
        string? preinstalled = Environment.GetEnvironmentVariable("LUMYTE_PREINSTALLED_WASM_VERSION");
        if (preinstalled is not null)
        {
            if (preinstalled != version)
            {
                throw new InvalidOperationException("The preinstalled workload set differs from global.json.");
            }

            if (!_preinstalledWasmVerified)
            {
                string actual = await DotNetAsync("workload", "--version").ConfigureAwait(false);
                string workloads = await DotNetAsync("workload", "list").ConfigureAwait(false);
                if (actual.Trim() != version || !System.Text.RegularExpressions.Regex.IsMatch(workloads, @"(?m)^\s*wasm-tools\s"))
                {
                    throw new InvalidOperationException("The image does not contain the exact required wasm-tools workload set.");
                }

                _preinstalledWasmVerified = true;
            }

            _wasmToolsPrepared = true;
            return;
        }

        await DotNetAsync("workload", "install", "wasm-tools", "--version", version).ConfigureAwait(false);
        _wasmToolsPrepared = true;
    }

    private Task<string> DotNetAsync(params string[] arguments) => DotNetWithEnvironmentAsync(new Dictionary<string, string?>(), arguments);

    private Task<string> DotNetWithEnvironmentAsync(IReadOnlyDictionary<string, string?> environment, params string[] arguments)
    {
        var overrides = new Dictionary<string, string?>(environment)
        {
            ["LUMYTE_BUILD_ASSEMBLY"] = Assembly.GetExecutingAssembly().Location,
            ["LumyteAgilityChannel"] = SelectedAgilityChannel,
            ["LUMYTE_PREBUILT_ROOT"] = Environment.GetEnvironmentVariable("LUMYTE_PREBUILT_CONSUMER") == "1" ? RepositoryDirectory : null,
        };
        overrides.TryAdd("LUMYTE_CPU_METHOD_PARALLELISM", null);
        overrides.TryAdd("LUMYTE_TEST_SERIAL", null);

        // Browser project references can evaluate the same managed dependency
        // with distinct interop properties. Serialize publication to keep their
        // shared output paths from being written concurrently.
        if (arguments.FirstOrDefault() == "publish" && !arguments.Any(argument => argument.StartsWith("-m:", StringComparison.Ordinal)))
        {
            arguments = [.. arguments, "-m:1"];
        }

        return ProcessRunner.RunAsync(DotNetExecutable, arguments, RootDirectory, overrides, includeStandardError: arguments.FirstOrDefault() == "format");
    }

    private Task<string> NodeAsync(params string[] arguments) => ToolAsync(NodeExecutable, arguments);

    private async Task<string> PythonAsync(params string[] arguments)
    {
        string python = await PythonRuntime.ResolveAsync(RootDirectory, null, Python).ConfigureAwait(false);
        return await ToolWithEnvironmentAsync(python, new Dictionary<string, string?>
        {
            ["PYTHONHOME"] = null,
            ["PYTHONPATH"] = null,
            ["PYTHONNOUSERSITE"] = "1",
        }, arguments).ConfigureAwait(false);
    }

    private Task<string> ToolAsync(string executable, params string[] arguments) => ToolWithEnvironmentAsync(executable, new Dictionary<string, string?>(), arguments);

    private Task<string> ToolWithEnvironmentAsync(string executable, IReadOnlyDictionary<string, string?> environment, params string[] arguments)
    {
        string path = Path.IsPathFullyQualified(executable) ? executable : FindExecutable(executable);
        return ProcessRunner.RunAsync(path, arguments, RootDirectory, environment);
    }
}
