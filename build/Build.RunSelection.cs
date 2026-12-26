using System.Collections.Immutable;
using Fallout.Common;
using Lumyte.Build.Planning;

namespace Lumyte.Build;

internal sealed partial class Build
{
    [Parameter("Comma-separated execution category patterns; Test defaults to Cpu and Benchmark uses its area default.")]
    public string? Categories { get; set; }

    [Parameter("JSON array of project path, name, directory or wildcard selections, combined with --project.")]
    public string? ProjectsJson { get; set; }

    [Parameter("Run only projects affected between --base and --head (also applies to benchmarks).")]
    public bool AffectedOnly { get; set; }

    [Parameter("Literal dotnet test/VSTest arguments as a JSON string array; xUnit adapter runsettings follow --.")]
    public string? TestArgumentsJson { get; set; }

    [Parameter("Literal BenchmarkDotNet arguments as a JSON string array.")]
    public string? BenchmarkArgumentsJson { get; set; }

    private ImmutableArray<string> SelectedProjectPatterns()
    {
        var patterns = RunSelection.Arguments(ProjectsJson).Select(pattern => Path.IsPathRooted(pattern)
            ? Path.GetRelativePath(RepositoryDirectory, pattern).Replace('\\', '/') : pattern).ToImmutableArray();
        return Project is null ? patterns : patterns.Add(Path.GetRelativePath(RepositoryDirectory, Path.GetFullPath(Project, RepositoryDirectory)).Replace('\\', '/'));
    }

    private ImmutableDictionary<string, string> RunProperties => ImmutableDictionary<string, string>.Empty
        .SetItems(GpuBackend is null ? [] : new Dictionary<string, string> { ["GpuBackend"] = GpuBackend })
        .SetItems(HostOnly ? new Dictionary<string, string> { ["ShouldUnsetParentConfigurationAndPlatform"] = "false" } : []);

    private bool _benchmarkScopeHasMatches;

    private bool BenchmarkInformational => RunSelection.Arguments(BenchmarkArgumentsJson).Any(argument => argument is "--help" or "-h" or "--list");

    private IEnumerable<string> BenchmarkRunnerArguments(string binary, string? mode, string filter, string? category, string output, bool list)
    {
        ImmutableArray<string> extra = RunSelection.Arguments(BenchmarkArgumentsJson);
        return !list && mode is null && BenchmarkInformational
            ? new[] { binary }.Concat(extra)
            : BenchmarkCatalog.Arguments(binary, mode, filter, category, output, list).Concat(extra);
    }

    private async Task<string[]> SelectBenchmarkProjectsAsync(string[] projects)
    {
        RunCandidate[] candidates = projects.Select(project => new RunCandidate(Path.GetRelativePath(RepositoryDirectory, project).Replace('\\', '/'), "Benchmark")).ToArray();
        ImmutableArray<RunCandidate> selected = RunSelection.Select(candidates, [], SelectedProjectPatterns());
        if (selected.IsEmpty) { return []; }
        _benchmarkScopeHasMatches = true;
        if (AffectedOnly)
        {
            if (string.IsNullOrWhiteSpace(Base)) { throw new ArgumentException("--affected-only requires --base."); }
            var planner = new BuildPlanner(RepositoryDirectory, DotNetExecutable, new Hosting.GitBuildSource(RepositoryDirectory), new RepositoryBuildAdapters(RepositoryDirectory, DotNetExecutable, NoBuild));
            BuildPlan plan = await planner.CreateAsync(new PlanningRequest(Base, Head, IncludeWorkingTree, MissingArtifactPolicy.BuildMissing)
            {
                Roots = selected.Select(project => project.ProjectPath).ToImmutableArray(),
                Configuration = Configuration,
                NoRestore = NoRestore || NoBuild,
                Properties = RunProperties,
                IsolateVariantOutputs = true,
            }, CancellationToken.None).ConfigureAwait(false);
            selected = RunSelection.Select(selected, [], [], plan.SelectedRootProjects.ToHashSet(StringComparer.Ordinal));
        }
        return selected.Select(project => Path.GetFullPath(project.ProjectPath, RepositoryDirectory)).ToArray();
    }

    private Task RunUnifiedTestsAsync() => RunUnifiedTestsAsync(null);

    private Task RunUnifiedTestsAsync(string? categoryAlias) => WithPlanCancellationAsync(async token =>
    {
        if (BuildPlanFile is not null) { throw new ArgumentException("Test selects its own plan; use plan-phase targets to execute a saved plan."); }
        if (AffectedOnly && string.IsNullOrWhiteSpace(Base)) { throw new ArgumentException("--affected-only requires --base."); }
        if (TestConcurrency is < 1 or > 64) { throw new ArgumentOutOfRangeException(nameof(TestConcurrency)); }
        string[] categories = (Categories ?? categoryAlias ?? "Cpu").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (categories.Length == 0 || categoryAlias is not null && !categories.Any(pattern => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(pattern, categoryAlias, true)))
        { throw new ArgumentException("Conflicting or empty test category selection."); }
        ImmutableArray<string> arguments = RunSelection.Arguments(TestArgumentsJson);
        RunSelection.ValidateTestArguments(arguments);
        var planner = new BuildPlanner(RepositoryDirectory, DotNetExecutable, new Hosting.GitBuildSource(RepositoryDirectory), new RepositoryBuildAdapters(RepositoryDirectory, DotNetExecutable, NoBuild));
        IReadOnlyList<BoundaryProject> discovered = await planner.ReadBoundaryGraphAsync(token,
            new PlanningRequest(Head, Head, false, MissingArtifactPolicy.BuildMissing)
            { Configuration = Configuration, Runtime = Runtime, Properties = RunProperties, NoRestore = NoRestore || NoBuild }).ConfigureAwait(false);
        RunCandidate[] candidates = discovered.Where(project => project.IsTest).Select(project => new RunCandidate(project.Project, project.Category)).Distinct().ToArray();
        if (categories.Any(pattern => !candidates.Any(candidate => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(pattern, candidate.Category, true))))
        { throw new ArgumentException("Unknown test category pattern."); }
        ImmutableArray<RunCandidate> selected = RunSelection.Select(candidates.Where(candidate => categoryAlias is null || candidate.Category.Equals(categoryAlias, StringComparison.OrdinalIgnoreCase)), categories, SelectedProjectPatterns());
        if (selected.IsEmpty) { throw new ArgumentException("No test projects match the requested categories and projects."); }
        var request = new PlanningRequest(Base ?? Head, Head, IncludeWorkingTree || !AffectedOnly && Head == "HEAD",
            NoBuild ? MissingArtifactPolicy.RequirePrebuilt : MissingArtifactPolicy.BuildMissing)
        {
            BuildAll = !AffectedOnly,
            VerifyAllRequestedTests = !AffectedOnly,
            Roots = selected.Select(project => project.ProjectPath).Distinct(StringComparer.Ordinal).ToImmutableArray(),
            Configuration = Configuration,
            Runtime = Runtime,
            Properties = RunProperties,
            NoRestore = NoRestore || NoBuild,
            IsolateVariantOutputs = true,
        };
        BuildPlan plan = await planner.CreateAsync(request, token).ConfigureAwait(false);
        if (plan.RequiresReplanning)
        {
            await CreatePlanExecutor().ExecuteAsync(plan, plan.Actions.Where(action => action.Kind is ActionKind.Build or ActionKind.Reuse)
                .Select(action => action.Id).ToImmutableArray(), token).ConfigureAwait(false);
            plan = await planner.CreateAsync(request, token).ConfigureAwait(false);
            if (plan.RequiresReplanning) { throw UnpreparedNativeInputs(plan, "Test native preparation did not converge."); }
        }
        plan = plan with
        {
            Actions = plan.Actions.Select(action => action.Kind == ActionKind.Verify ? action with
            {
                RunnerArguments = arguments,
                TestConcurrency = TestConcurrency,
                Properties = action.Properties.SetItem("VSTestLogger", "trx").SetItem("VSTestResultsDirectory",
                    Path.Combine(RepositoryDirectory, "artifacts/test-results", action.Category ?? "Tests", Fingerprint.Hash(action.Id)))
                    .SetItems(TestDiagnostics ? new Dictionary<string, string>
                    {
                        ["VSTestBlameHang"] = "true",
                        ["VSTestBlameHangDumpType"] = "None",
                        ["VSTestBlameHangTimeout"] = "90s",
                        ["VSTestDiag"] = Path.Combine(RepositoryDirectory, "artifacts/test-results", action.Category ?? "Tests", Fingerprint.Hash(action.Id), "vstest.log"),
                    } : new Dictionary<string, string>()),
            } : action).ToImmutableArray(),
        };
        string file = Path.Combine(RepositoryDirectory, "artifacts/plans/test.json");
        await WriteCpuPlanAsync(file, plan, token).ConfigureAwait(false);
        var ids = plan.Actions.Where(action => action.Kind == ActionKind.Verify).Select(action => action.Id).ToImmutableArray();
        if (!ids.IsEmpty)
        {
            // Category-owned support projects and deployment assets remain authoritative.
            string[] deploymentCategories = plan.Actions.Where(action => action.Kind == ActionKind.Verify && action.Category is not null)
                .Select(action => action.Category!).Distinct(StringComparer.Ordinal).Where(category => File.Exists(Path.Combine(RepositoryDirectory, "tests/Categories/Test" + category + ".proj"))).ToArray();
            if (deploymentCategories.Length > 0)
            {
                string? originalProject = Project;
                try
                {
                    Project = null;
                    await ExportTestCachesAsync(deploymentCategories, plan.Actions.Where(action => action.Kind == ActionKind.Verify)
                        .Select(action => action.ProjectPath).ToHashSet(StringComparer.Ordinal)).ConfigureAwait(false);
                }
                finally { Project = originalProject; }
            }
            await CreatePlanExecutor().ExecuteAsync(plan, RunSelection.Prerequisites(plan, ids), token).ConfigureAwait(false);
        }
        Console.WriteLine($"Completed {ids.Length} selected test variants.");
    });
}
