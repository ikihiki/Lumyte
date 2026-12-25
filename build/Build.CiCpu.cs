using System.Collections.Immutable;
using System.Text.Json;
using Fallout.Common;
using Lumyte.Build.Planning;

namespace Lumyte.Build;

internal sealed partial class Build
{
    [Parameter("CPU CI routing result, written only after successful orchestration.")]
    public string CiRouteFile { get; set; } = "artifacts/plans/cpu-route.json";

    private Target CiCpu => definition => definition.Executes(() => WithPlanCancellationAsync(async token =>
    {
        string route = Path.GetFullPath(CiRouteFile, RepositoryDirectory);
        Directory.CreateDirectory(Path.GetDirectoryName(route)!);
        File.Delete(route);
        RejectAffectedSelectors();
        if (string.IsNullOrWhiteSpace(Base)) { throw new ArgumentException("CiCpu requires --base."); }
        if (IncludeWorkingTree || Runtime is not null || Configuration != "Release")
        {
            throw new ArgumentException("CiCpu requires committed inputs, Release configuration, and no runtime override.");
        }
        BuildPlan plan;
        try
        {
            plan = await new BuildPlanner(RepositoryDirectory, DotNetExecutable, new Hosting.GitBuildSource(RepositoryDirectory)).CreateAsync(
                new PlanningRequest(Base, Head, false, MissingArtifactPolicy.BuildMissing) { Configuration = "Release", IsolateVariantOutputs = true }, token).ConfigureAwait(false);
        }
        catch (Exception error) when (CpuCiPlan.TryLegacyReason(error, out _))
        {
            await WriteCpuJsonAsync(route, new { mode = "legacy", reason = error.Message, counts = new { build = 0, reuse = 0, publish = 0, verify = 0 } }, token).ConfigureAwait(false);
            return;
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
        string planPath = Path.GetFullPath("artifacts/plans/cpu.json", RepositoryDirectory);
        await WriteCpuJsonAsync(planPath, plan, token).ConfigureAwait(false);
        if (plan.RequiresReplanning)
        {
            await WriteCpuJsonAsync(route, new { mode = "legacy", reason = "Native preparation requires replanning.", counts = new { build = 0, reuse = 0, publish = 0, verify = 0 } }, token).ConfigureAwait(false);
            return;
        }
        ImmutableArray<PlannedAction> selected = await CpuCiPlan.ExecuteAsync(plan, CreatePlanExecutor(), token).ConfigureAwait(false);
        await WriteCpuJsonAsync(route, new
        {
            mode = "affected",
            reason = selected.IsEmpty ? "No affected CPU verification." : "Affected CPU verification completed.",
            counts = new
            {
                build = selected.Count(a => a.Kind == ActionKind.Build),
                reuse = selected.Count(a => a.Kind == ActionKind.Reuse),
                publish = selected.Count(a => a.Kind == ActionKind.Publish),
                verify = selected.Count(a => a.Kind == ActionKind.Verify),
            },
        }, token).ConfigureAwait(false);
    }));

    private static async Task WriteCpuJsonAsync<T>(string path, T value, CancellationToken token)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(value, _planJson), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
