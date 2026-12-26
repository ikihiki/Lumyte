using System.Collections.Immutable;
using System.Text.Json;
using Fallout.Common;
using Lumyte.Build.Planning;

namespace Lumyte.Build;

internal sealed partial class Build
{
    private Target CiCpu => definition => definition.Executes(() => WithPlanCancellationAsync(async token =>
    {
        string planPath = Path.GetFullPath("artifacts/plans/cpu.json", RepositoryDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(planPath)!);
        File.Delete(planPath);
        RejectAffectedSelectors();
        if (string.IsNullOrWhiteSpace(Base)) { throw new ArgumentException("CiCpu requires --base."); }
        if (IncludeWorkingTree || Runtime is not null || Configuration != "Release")
        {
            throw new ArgumentException("CiCpu requires committed inputs, Release configuration, and no runtime override.");
        }
        var planner = new BuildPlanner(RepositoryDirectory, DotNetExecutable, new Hosting.GitBuildSource(RepositoryDirectory), new RepositoryBuildAdapters(RepositoryDirectory, DotNetExecutable));
        var request = new PlanningRequest(Base, Head, false, MissingArtifactPolicy.BuildMissing) { Configuration = "Release", IsolateVariantOutputs = true, RequestedCategory = "Cpu" };
        BuildPlan plan = await planner.CreateAsync(request, token).ConfigureAwait(false);
        if (plan.RequiresReplanning)
        {
            await WriteCpuPlanAsync(planPath, plan, token).ConfigureAwait(false);
            await CreatePlanExecutor().ExecuteAsync(plan,
                plan.Actions.Where(action => action.Kind is ActionKind.Build or ActionKind.Reuse).Select(action => action.Id).ToImmutableArray(), token).ConfigureAwait(false);
            plan = await planner.CreateAsync(request, token).ConfigureAwait(false);
            if (plan.RequiresReplanning) { throw UnpreparedNativeInputs(plan, "Native preparation did not produce required CPU inputs."); }
        }
        plan = plan with
        {
            Actions = plan.Actions.Select(action => action.Kind == ActionKind.Verify && string.Equals(action.Category, "Cpu", StringComparison.OrdinalIgnoreCase)
                ? action with
                {
                    Properties = action.Properties.SetItem("VSTestLogger", "trx").SetItem("VSTestResultsDirectory",
                        Path.Combine(RepositoryDirectory, "artifacts", "test-results", "Cpu", Fingerprint.Hash(action.Id))),
                }
                : action).ToImmutableArray(),
        };
        await WriteCpuPlanAsync(planPath, plan, token).ConfigureAwait(false);
        ImmutableArray<PlannedAction> selected = await CpuCiPlan.ExecuteAsync(plan, CreatePlanExecutor(), token).ConfigureAwait(false);
        Console.WriteLine($"Completed {selected.Count(action => action.Kind == ActionKind.Verify)} affected CPU verification actions.");
    }));

    private static async Task WriteCpuPlanAsync(string path, BuildPlan plan, CancellationToken token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(plan, _planJson), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
