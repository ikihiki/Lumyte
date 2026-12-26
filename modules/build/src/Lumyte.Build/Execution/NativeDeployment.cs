using System.Collections.Immutable;
using Lumyte.Build.Artifacts;
using Lumyte.Build.Planning;

namespace Lumyte.Build.Execution;

/// <summary>Places declared native publication assets from a validated consumer dependency closure.</summary>
public static class NativeDeployment
{
    /// <summary>Returns the consumer and evaluated managed runtime dependencies, excluding build-only tools.</summary>
    /// <param name="plan">The validated owning plan.</param>
    /// <param name="consumer">The prepared managed deployment root.</param>
    public static IReadOnlyList<PlannedAction> ManagedClosure(BuildPlan plan, PlannedAction consumer)
        => NativeConsumer.DeploymentActions(plan, consumer);

    /// <summary>Projects native Publish assets after SDK distribution, before capturing the publication cache.</summary>
    /// <param name="root">The canonical repository root.</param>
    /// <param name="dotnetPath">The selected SDK executable.</param>
    /// <param name="plan">The validated owning plan.</param>
    /// <param name="consumer">The prepared managed distribution root.</param>
    /// <param name="outputDirectory">The authorized repository-local distribution directory.</param>
    /// <param name="token">Cancellation for copying.</param>
    public static Task PlacePublicationAsync(string root, string dotnetPath, BuildPlan plan, PlannedAction consumer,
        string outputDirectory, CancellationToken token = default)
    {
        string relative = Path.GetRelativePath(root, Path.GetFullPath(outputDirectory, root)).Replace('\\', '/');
        _ = ArtifactPaths.Resolve(root, relative);
        return NativeConsumer.PlaceAsync(root, dotnetPath, plan,
            consumer with { Kind = ActionKind.Publish, OutputDirectories = ImmutableArray.Create(relative) }, false, token);
    }
}
