using Fallout.Common;

namespace Lumyte.Build;

internal sealed partial class Build
{
    [Parameter("Maximum concurrent CPU test methods per assembly (1-64).")]
    public int TestConcurrency { get; set; } = 4;

    [Parameter("Enable managed VSTest diagnostics and a 90-second per-test hang timeout without dumps.")]
    public bool TestDiagnostics { get; set; }

    private Target Test => definition => definition.DependsOn(TestCpu);

    private Target TestCpu => definition => definition.Executes(() => RunTestLaneAsync("Cpu"));

    private Target TestIntegration => definition => definition.Executes(() => RunTestLaneAsync("Integration"));

    private Target TestGpu => definition => definition.Executes(() => RunTestLaneAsync("Gpu"));

    private Target TestGpuValidation => definition => definition.DependsOn(TestGpu).Executes(PipelineValidationAsync);

    private Target TestBrowserContracts => definition => definition.Executes(TestBrowserContractsAsync);

    private Target TestNative => definition => definition.Executes(TestCefSupervisorAsync);

    private Target TestRust => definition => definition.Executes(TestRustAsync);

    private Target TestWindowing => definition => definition.DependsOn(Compile).Executes(TestWindowingAsync);

    private Target TestDiagnosticsProcesses => definition => definition.DependsOn(Compile).Executes(TestDiagnosticsProcessesAsync);

    private Target TestDiagnosticsUi => definition => definition.DependsOn(Compile).Executes(TestDiagnosticsUiAsync);

    private Target TestSignals => definition => definition.DependsOn(Compile).Executes(TestSignalsAsync);

    private Target TestText => definition => definition.DependsOn(Compile).Executes(TestTextAsync);

    private Target TestAot => definition => definition.Executes(() => TestPublishedAotAsync());

    private Target TestAotGroup1 => definition => definition.Executes(() => TestPublishedAotAsync("balanced-1"));

    private Target TestAotGroup2 => definition => definition.Executes(() => TestPublishedAotAsync("balanced-2"));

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

        var arguments = new List<string> { "publish", "tests/Categories/Test" + category + ".proj", "-c", Configuration };
        if (NoBuild)
        {
            arguments.Add("--no-build");
        }

        if (NoRestore)
        {
            arguments.Add("--no-restore");
        }

        if (Project is not null)
        {
            arguments.Add("-p:TestProjectPattern=" + ResolveTestCategoryProject(category));
        }

        await DotNetAsync(arguments.ToArray()).ConfigureAwait(false);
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
            "msbuild", "tests/Categories/Test" + category + ".proj", "-target:Test",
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
