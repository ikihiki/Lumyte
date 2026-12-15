using Lumyte.Graphics.Pipelines;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using RenderGraphBuilder = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

namespace Lumyte.Resources.Graphics.Tests;

/// <summary>Verifies shared resource extensions and parent-graph ownership.</summary>
public sealed partial class ImportLifetimeTests
{
    /// <summary>Preloaded acquisitions use one selected publication and retain their leases independently of its snapshot.</summary>
    /// <returns>Completion of graph and manager ownership checks.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task FrameSnapshotIsSelectedBeforeAcquisitionAndLeasesOutliveItAsync()
    {
        await using ServiceProvider provider = CreateProvider();
        await using ResourceExecutionHost execution = await ResourceExecutionHost.StartAsync(provider);
        ResourceManager manager = provider.GetRequiredService<ResourceManager>();
        using ResourceReference<CpuValue> first = await manager.RetainAsync(new ResourceKey<CpuValue>("first"));
        using ResourceSnapshot snapshot = manager.CaptureSnapshot();
        using ResourceReference<CpuValue> later = await manager.RetainAsync(new ResourceKey<CpuValue>("later"));
        using ResourceSnapshot newer = manager.CaptureSnapshot();
        using var graph = new RenderGraphBuilder();
        ResourceRenderGraphImports imports = graph.ImportResources(manager).UseSnapshot(snapshot);
        CpuValue value = imports.Acquire(first);

        using (ResourceLease<CpuValue> expected = first.Pin(snapshot))
        {
            Assert.Same(expected.Value, value);
        }

        Assert.Throws<InvalidOperationException>(() => imports.Acquire(later));
        Assert.Throws<InvalidOperationException>(() => imports.UseSnapshot(newer));
        Assert.Throws<ArgumentException>(() => imports.Acquire(newer, first.Handle));
        using CompiledGraphicsPipeline plan = graph.Compile();
        graph.Dispose();
        snapshot.Dispose();
        newer.Dispose();
        first.Dispose();
        later.Dispose();

        Assert.Equal(1, await manager.TrimAsync());
        plan.Dispose();
        Assert.Equal(1, await manager.TrimAsync());
    }

    /// <summary>A borrowed import context does not accept a reference from another manager.</summary>
    /// <returns>Completion of reference and manager cleanup.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task PreloadedReferencesMustBelongToTheBoundManagerAsync()
    {
        await using ServiceProvider first = CreateProvider();
        await using ServiceProvider second = CreateProvider();
        await using ResourceExecutionHost secondExecution = await ResourceExecutionHost.StartAsync(second);
        using ResourceReference<CpuValue> reference = await second.GetRequiredService<ResourceManager>().RetainAsync(new ResourceKey<CpuValue>("foreign"));
        using var graph = new RenderGraphBuilder();
        ResourceRenderGraphImports imports = graph.ImportResources(first.GetRequiredService<ResourceManager>());

        Assert.Throws<ArgumentException>(() => imports.Acquire(reference));
    }

    /// <summary>An acquisition finishing after graph abandonment returns its reference without leaking a lease.</summary>
    /// <returns>Completion of the pending load and resource reclamation.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task PendingAcquisitionReturnsOwnershipWhenGraphClosesAsync()
    {
        var pending = new PendingBuild();
        var services = new ServiceCollection();
        services.AddSingleton(pending);
        services.AddMemoryManagement();
        services.AddResources(builder => builder.UseSource<TestSource>().AddSourcePipeline<CpuValue, PendingStage>());
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using ResourceExecutionHost execution = await ResourceExecutionHost.StartAsync(provider);
        ResourceManager manager = provider.GetRequiredService<ResourceManager>();
        using var graph = new RenderGraphBuilder();
        Task<CpuValue> acquisition = graph.ImportResources(manager).AcquireAsync(new ResourceKey<CpuValue>("pending")).AsTask();
        await pending.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        graph.Dispose();
        pending.Continue.SetResult();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => acquisition);
        Assert.Equal(1, await manager.TrimAsync());
        Assert.Equal(1, pending.Released);
    }
}
