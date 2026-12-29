using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Fallout.Common;
using Lumyte.Build.Execution;
using Lumyte.Build.Modules;
using Lumyte.Build.Native;
using Lumyte.Build.Planning;

namespace Lumyte.Build;

internal sealed partial class Build
{
    [Parameter("Git baseline for affected planning (required by PlanAffected).")]
    public string? Base { get; set; }

    [Parameter("Git head for affected planning.")]
    public string Head { get; set; } = "HEAD";

    [Parameter("Include index, working-tree and untracked inputs at HEAD.")]
    public bool IncludeWorkingTree { get; set; }

    [Parameter("Missing artifact policy: BuildMissing or RequirePrebuilt.")]
    public string MissingArtifacts { get; set; } = "BuildMissing";

    [Parameter("Serialized affected build plan to execute.")]
    public string? BuildPlanFile { get; set; }

    [Parameter("Local artifact cache directory. Separate caches by trust boundary.")]
    public string? ArtifactCache { get; set; }

    [Parameter("Maximum independent managed builds (1-32); native actions and tests remain serial.")]
    public int ManagedBuildParallelism { get; set; } = 2;

    private static readonly JsonSerializerOptions _planJson = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private Target PlanAffected => definition => definition.Executes(() => WithPlanCancellationAsync(async token =>
    {
        RejectAffectedSelectors();
        if (string.IsNullOrWhiteSpace(Base))
        {
            throw new ArgumentException("PlanAffected requires --base.");
        }

        if (!Enum.TryParse<MissingArtifactPolicy>(MissingArtifacts, ignoreCase: false, out MissingArtifactPolicy policy) || !Enum.IsDefined(policy))
        {
            throw new ArgumentException("--missing-artifacts must be BuildMissing or RequirePrebuilt.");
        }

        var planner = new BuildPlanner(RepositoryDirectory, DotNetExecutable, new Hosting.GitBuildSource(RepositoryDirectory), new RepositoryBuildAdapters(RepositoryDirectory, DotNetExecutable));
        var request = new PlanningRequest(Base, Head, IncludeWorkingTree, policy)
        {
            Configuration = Configuration,
            Runtime = Runtime,
            NoRestore = NoRestore,
            IsolateVariantOutputs = true,
        };
        BuildPlan plan = await planner.CreateAsync(request, token).ConfigureAwait(false);
        string path = Path.GetFullPath(BuildPlanFile ?? "artifacts/plans/affected.json", RepositoryDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(plan, _planJson), token).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }

        Console.WriteLine($"Plan: {path}");
        foreach (PlannedAction action in plan.Actions)
        {
            Console.WriteLine($"{action.Kind,-8} {action.ProjectPath} ({action.VariantKey}): {string.Join("; ", action.Reasons)}");
        }
    }));

    private Target CompileAffected => definition => definition.Executes(() => RunPlanPhaseAsync(ActionKind.Build));

    private Target CheckBoundaries => definition => definition.Executes(() => WithPlanCancellationAsync(async token =>
    {
        RejectAffectedSelectors();
        var catalog = ModuleCatalog.Load(RepositoryDirectory);
        var planner = new BuildPlanner(RepositoryDirectory, DotNetExecutable, new Hosting.GitBuildSource(RepositoryDirectory), new RepositoryBuildAdapters(RepositoryDirectory, DotNetExecutable));
        await planner.CheckBoundariesAsync(token).ConfigureAwait(false);
        Console.WriteLine($"Checked {catalog.Projects.Count} owned projects in {catalog.Definitions.Length} modules.");
    }));

    private Task RunPlanPhaseAsync(ActionKind phase, string? category = null) => WithPlanCancellationAsync(async token =>
    {
        RejectAffectedSelectors();
        if (string.IsNullOrWhiteSpace(BuildPlanFile))
        {
            throw new ArgumentException("This target requires --build-plan-file.");
        }

        if (phase == ActionKind.Build && NoBuild)
        {
            throw new ArgumentException("CompileAffected cannot be combined with --no-build; use RequirePrebuilt for missing-dependency policy.");
        }

        if (phase == ActionKind.Verify && (!NoBuild || !NoRestore))
        {
            throw new ArgumentException("Verification with --build-plan-file requires --no-build --no-restore.");
        }

        string path = Path.GetFullPath(BuildPlanFile, RepositoryDirectory);
        BuildPlan plan = JsonSerializer.Deserialize<BuildPlan>(await File.ReadAllTextAsync(path, token).ConfigureAwait(false), _planJson)
            ?? throw new InvalidDataException("Empty build plan.");
        if (ExplicitArgument("--configuration") && Configuration != plan.Configuration)
        {
            throw new ArgumentException("Configuration differs from the saved plan.");
        }

        if (ExplicitArgument("--runtime") && Runtime != plan.Runtime)
        {
            throw new ArgumentException("Runtime differs from the saved plan.");
        }

        if (plan.RequiresReplanning && phase != ActionKind.Build)
        {
            throw new InvalidOperationException("This plan contains native preparation only. Run CompileAffected and then PlanAffected again before managed publish or verification.");
        }

        var selected = plan.Actions.Where(action =>
            (phase == ActionKind.Build ? action.Kind is ActionKind.Build or ActionKind.Reuse : action.Kind == phase)
            && (category is null || string.Equals(action.Category, category, StringComparison.OrdinalIgnoreCase)))
            .Select(action => action.Id).ToImmutableArray();
        if (selected.IsEmpty && category is "Browser" or "Aot")
        {
            throw new NotSupportedException($"The saved plan contains no {category} publication. This platform must have an explicit publication adapter before plan-scoped execution.");
        }

        PlanExecutor executor = CreatePlanExecutor();
        await executor.ExecuteAsync(plan, selected, token).ConfigureAwait(false);
        if (plan.RequiresReplanning)
        {
            Console.WriteLine("Native preparation completed; run PlanAffected again to resolve generated managed inputs.");
        }

        Console.WriteLine($"Completed {selected.Length} planned {phase} actions{(category is null ? string.Empty : " (" + category + ")")}.");
    });

    private PlanExecutor CreatePlanExecutor() => new(RepositoryDirectory,
        ArtifactCache is null ? null : Path.GetFullPath(ArtifactCache, RepositoryDirectory), DotNetExecutable, worker: new MSBuildWorker(RepositoryDirectory, DotNetExecutable, noRestore: NoRestore), nativeWorker: new NativeBuildWorker(), source: new Hosting.GitBuildSource(RepositoryDirectory), maxBuildParallelism: ManagedBuildParallelism);

    private static void ValidatePlanCommandLine()
    {
        if (!ExplicitArgument("--build-plan-file"))
        {
            return;
        }

        string[] arguments = Environment.GetCommandLineArgs();
        var requested = new List<string>();
        for (int index = 0; index < arguments.Length; index++)
        {
            if (arguments[index].StartsWith("--target=", StringComparison.OrdinalIgnoreCase))
            {
                requested.Add(arguments[index][9..]);
            }
            else if (arguments[index].Equals("--target", StringComparison.OrdinalIgnoreCase))
            {
                for (int next = index + 1; next < arguments.Length && !arguments[next].StartsWith('-'); next++)
                {
                    requested.Add(arguments[next]);
                }
            }
        }

        string[] supported = ["PlanAffected", "CompileAffected", "Native", "NativeDeclared", "Publish", "PublishTestCpu", "PublishTestIntegration", "PublishTestGpu", "Test", "TestCpu", "TestIntegration", "TestGpu", "PublishBrowser", "PublishAot"];
        if (requested.Count == 0 || requested.SelectMany(name => name.Split(',')).Any(name => !supported.Contains(name, StringComparer.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("--build-plan-file is supported only by explicit affected-build, native, publish, and selected test targets; it cannot be ignored by a legacy target.");
        }
    }

    private void RejectAffectedSelectors()
    {
        if (Project is not null || ExplicitArgument("--solution"))
        {
            throw new ArgumentException("Module planning cannot be combined with --project or an explicit --solution.");
        }
    }

    private static bool ExplicitArgument(string name) => Environment.GetCommandLineArgs().Any(arg =>
        string.Equals(arg, name, StringComparison.OrdinalIgnoreCase) || arg.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase));

    private static async Task WithPlanCancellationAsync(Func<CancellationToken, Task> action)
    {
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler handler = (_, args) =>
        {
            args.Cancel = true;
            cancellation.Cancel();
        };
        Console.CancelKeyPress += handler;
        try
        {
            await action(cancellation.Token).ConfigureAwait(false);
        }
        finally
        {
            Console.CancelKeyPress -= handler;
        }
    }
}
