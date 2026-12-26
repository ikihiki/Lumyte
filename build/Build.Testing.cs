using System.Collections.Immutable;
using Fallout.Common;

namespace Lumyte.Build;

internal sealed partial class Build
{
    [Parameter("Optional GPU backend for authoritative category discovery and build variants.")]
    public string? GpuBackend { get; set; }

    [Parameter("Maximum concurrent CPU test methods per assembly (1-64).")]
    public int TestConcurrency { get; set; } = 4;

    [Parameter("Enable managed VSTest diagnostics and a 90-second per-test hang timeout without dumps.")]
    public bool TestDiagnostics { get; set; }

    private Target Test => definition => definition.Executes(RunUnifiedTestsAsync);

    private Target TestCpu => definition => definition.Executes(() => BuildPlanFile is null ? RunUnifiedTestsAsync("Cpu") : RunTestLaneAsync("Cpu"));

    private Target TestIntegration => definition => definition.Executes(() => BuildPlanFile is null ? RunUnifiedTestsAsync("Integration") : RunTestLaneAsync("Integration"));

    private Target TestGpu => definition => definition.Executes(() => BuildPlanFile is null ? RunUnifiedTestsAsync("Gpu") : RunTestLaneAsync("Gpu"));

    private Target TestGpuValidation => definition => definition.DependsOn(TestGpu).Executes(PipelineValidationAsync);

    private Target TestBrowserContracts => definition => definition.Executes(TestBrowserContractsAsync);

    private Target TestNative => definition => definition.Executes(TestRustAsync);

    private Target TestRust => definition => definition.Executes(TestRustAsync);

    private Target TestWindowing => definition => definition.DependsOn(Compile).Executes(TestWindowingAsync);

    private Target TestDiagnosticsProcesses => definition => definition.DependsOn(Compile).Executes(TestDiagnosticsProcessesAsync);

    private Target TestDiagnosticsUi => definition => definition.DependsOn(Compile).Executes(TestDiagnosticsUiAsync);

    private Target TestSignals => definition => definition.DependsOn(Compile).Executes(TestSignalsAsync);

    private Target TestText => definition => definition.DependsOn(Compile).Executes(TestTextAsync);

    private Target TestAot => definition => definition.Executes(() => TestPublishedAotAsync());

    private Target TestAotGroup1 => definition => definition.Executes(() => TestPublishedAotAsync("balanced-1"));

    private Target TestAotGroup2 => definition => definition.Executes(() => TestPublishedAotAsync("balanced-2"));

    private Target CompileTestCpu => definition => definition.Executes(() => CompileTestCategoryAsync("Cpu"));
    private Target CompileTestIntegration => definition => definition.Executes(() => CompileTestCategoryAsync("Integration"));
    private Target CompileTestGpu => definition => definition.Executes(() => CompileTestCategoryAsync("Gpu"));

    private async Task CompileTestCategoryAsync(string category)
    {
        if (NoBuild) { return; }
        if (BuildPlanFile is not null) { throw new ArgumentException("Category compilation cannot ignore --build-plan-file."); }
        var query = new List<string> { "msbuild", Path.Combine(RepositoryDirectory, "tests/Categories/Test" + category + ".proj"), "-nologo", "-target:CollectProjects", "-getItem:ProjectReference", "-p:Configuration=" + Configuration };
        if (GpuBackend is not null) { query.Add("-p:GpuBackend=" + GpuBackend); }
        if (Runtime is not null) { query.Add("-p:RuntimeIdentifier=" + Runtime); }
        if (Project is not null) { query.Add("-p:TestProjectPattern=" + ResolveTestCategoryProject(category)); }
        using var discovery = System.Text.Json.JsonDocument.Parse(await DotNetAsync(query.ToArray()).ConfigureAwait(false));
        var roots = discovery.RootElement.GetProperty("Items").GetProperty("ProjectReference").EnumerateArray()
            .Select(item => Path.GetRelativePath(RepositoryDirectory, item.GetProperty("FullPath").GetString()!).Replace('\\', '/'))
            .Distinct(StringComparer.Ordinal).ToImmutableArray();
        await CompileCachedRootsAsync(roots).ConfigureAwait(false);
    }

    private Target PublishTestCpu => definition => definition.Executes(() => PublishTestCategoryAsync("Cpu"));

    private Target PublishTestIntegration => definition => definition.Executes(() => PublishTestCategoryAsync("Integration"));

    private Target PublishTestGpu => definition => definition.Executes(() => PublishTestCategoryAsync("Gpu"));

    private async Task PublishTestCategoryAsync(string category)
    {
        if (BuildPlanFile is not null)
        {
            await RunPlanPhaseAsync(Lumyte.Build.Planning.ActionKind.Publish, category).ConfigureAwait(false);
            return;
        }

        string? previous = Categories;
        try { Categories = category; await PrepareSdkCacheAsync(NoBuild).ConfigureAwait(false); }
        finally { Categories = previous; }
    }

    private async Task RunTestLaneAsync(string category)
    {
        if (BuildPlanFile is not null)
        {
            await RunPlanPhaseAsync(Lumyte.Build.Planning.ActionKind.Verify, category).ConfigureAwait(false);
            return;
        }

        if (!NoBuild)
        {
            await PublishTestCategoryAsync(category).ConfigureAwait(false);
        }

        var arguments = new List<string>
        {
            "msbuild", Path.Combine(RepositoryDirectory, "tests/Categories/Test" + category + ".proj"), "-target:Test",
            "-p:Configuration=" + Configuration, "-p:TestConcurrency=" + TestConcurrency.ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        if (Project is not null)
        {
            arguments.Add("-p:TestProjectName=" + Path.GetFileNameWithoutExtension(ResolveTestCategoryProject(category)));
        }

        if (TestDiagnostics)
        {
            arguments.Add("-p:TestDiagnostics=true");
        }

        await DotNetAsync(arguments.ToArray()).ConfigureAwait(false);
    }

    private string ResolveTestCategoryProject(string category)
    {
        string suffix = category == "Cpu" ? ".Tests.csproj" : ".Tests." + category + ".csproj";
        string path = Path.GetFullPath(Project!, RepositoryDirectory);
        if (Directory.Exists(path))
        {
            return Directory.GetFiles(path, "*" + suffix).Single();
        }

        if (!path.EndsWith(suffix, StringComparison.Ordinal))
        {
            throw new ArgumentException("The selected project must end with " + suffix + ".");
        }

        return path;
    }

    private async Task TestProjectCategoriesAsync(string project)
    {
        string directory = Path.GetFullPath(project, RepositoryDirectory);
        if (File.Exists(directory))
        {
            directory = Path.GetDirectoryName(directory)!;
        }

        foreach (string path in Directory.GetFiles(directory, "*.csproj").Order(StringComparer.Ordinal))
        {
            await DotNetAsync("test", path, "-c", Configuration, "--no-build", "--no-restore").ConfigureAwait(false);
        }
    }

}
