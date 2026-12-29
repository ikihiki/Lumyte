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
    /// <summary>Places native runtime/publication files from verified transferred entries without replaying producer tools or environment.</summary>
    /// <param name="root">The consumer repository root.</param>
    /// <param name="plan">The recorded plan whose selected cache entries have been verified and restored.</param>
    /// <param name="consumer">The managed root bound to its native producer prerequisites.</param>
    /// <param name="outputDirectory">The authorized consumer execution directory.</param>
    /// <param name="token">Cancellation for copying.</param>
    public static Task PlaceCachedPublicationAsync(string root, BuildPlan plan, PlannedAction consumer,
        string outputDirectory, CancellationToken token = default)
    {
        string relative = Path.GetRelativePath(root, Path.GetFullPath(outputDirectory, root)).Replace('\\', '/');
        _ = ArtifactPaths.Resolve(root, relative);
        return NativeConsumer.PlaceAsync(root, "dotnet", plan,
            consumer with { Kind = ActionKind.Publish, OutputDirectories = ImmutableArray.Create(relative) }, false, token,
            action => NativeConsumer.CachedResults(plan, action));
    }

}
