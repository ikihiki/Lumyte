using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace Lumyte.Resources.Graphics.Tests;

/// <summary>Verifies shared resource extensions and parent-graph ownership.</summary>
public sealed partial class ImportLifetimeTests
{
    private static ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();
        services.AddSingleton<GraphicsTestState>();
        services.AddMemoryManagement();
        services.AddResources(builder => builder.UseSource<TestSource>().AddSourcePipeline<CpuValue, CpuStage>());
        return services.BuildServiceProvider();
    }

    private sealed record Consumer(ResourceRenderGraphImports Imports);

    private sealed class PendingBuild
    {
        internal TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal int Released { get; set; }
    }

    private sealed class PendingStage(PendingBuild pending) : IResourceSourceStage<CpuValue>
    {
        public async ValueTask<CpuValue> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            pending.Started.SetResult();
            await pending.Continue.Task.WaitAsync(cancellationToken);
            return new();
        }

        public ValueTask ReleaseAsync(CpuValue resource)
        {
            pending.Released++;
            return ValueTask.CompletedTask;
        }
    }
}
