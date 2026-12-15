using System.Reflection;

namespace Lumyte.Resources.Tests;

/// <summary>Checks immutable watch snapshots and incremental build ownership.</summary>
public sealed partial class ResourceWatchTargetsTests
{
    private static (IResourceWatchTargets Targets, Action<ResourceId> Track, Action<IEnumerable<ResourceId>> CompleteBuild) CreateTargets()
    {
        Type type = typeof(ResourceManager).Assembly.GetType("Lumyte.Resources.ResourceWatchTargets", throwOnError: true)!;
        object instance = Activator.CreateInstance(type, nonPublic: true)!;
        Action<ResourceId> track = type.GetMethod("Track", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Action<ResourceId>>(instance);
        Action<IEnumerable<ResourceId>> completeBuild = type.GetMethod("CompleteBuild", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Action<IEnumerable<ResourceId>>>(instance);
        return ((IResourceWatchTargets)instance, track, completeBuild);
    }
}
