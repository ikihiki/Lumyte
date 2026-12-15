using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Hardware checks for tile-local drawing content.</summary>
public sealed partial class MapVisualTests
{
    private sealed class ContentRuntime : IResourceRuntime, IResourceExecutor
    {
        public IResourceExecutor Executor => this;

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => context.ExecuteAsync(cancellationToken);

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource) => stage.ReleaseAsync(resource, runtime);

        public ValueTask StreamAsync(IResourceStreamWork work, CancellationToken cancellationToken) => work.ExecuteAsync(cancellationToken);
    }
}
