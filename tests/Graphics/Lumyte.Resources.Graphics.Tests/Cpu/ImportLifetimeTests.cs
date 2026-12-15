using Lumyte.Graphics.Pipelines;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using RenderGraphBuilder = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

namespace Lumyte.Resources.Graphics.Tests;

/// <summary>Verifies shared resource extensions and parent-graph ownership.</summary>
public sealed partial class ImportLifetimeTests
{
    /// <summary>Independent extensions share one borrowed import context, whose manager is fixed for the graph.</summary>
    /// <returns>Completion of manager disposal.</returns>
    [Fact]
    public async Task ExtensionsShareTheConfiguredManagerAsync()
    {
        await using ServiceProvider first = CreateProvider();
        await using ServiceProvider second = CreateProvider();
        ResourceManager manager = first.GetRequiredService<ResourceManager>();
        using GraphicsPipelineExtensions extensions = await new GraphicsPipelineExtensionsBuilder()
            .AddResources(manager).Add(graph => new Consumer(graph.ImportResources())).BuildAsync();
        using var graph = new RenderGraphBuilder(extensions: extensions);
        ResourceRenderGraphImports imports = graph.ImportResources();

        Assert.Same(imports, graph.ImportResources(manager));
        Assert.Same(imports, graph.GetExtension<Consumer>().Imports);
        Assert.Same(graph, imports.Graph);
        Assert.Throws<ArgumentException>(() => graph.ImportResources(second.GetRequiredService<ResourceManager>()));

        using CompiledGraphicsPipeline plan = graph.Compile();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => imports.AcquireAsync(new ResourceKey<CpuValue>("closed")).AsTask());
    }

    /// <summary>Explicit attachment is cached and rejects manager changes without an extension configuration.</summary>
    /// <returns>Completion of manager disposal.</returns>
    [Fact]
    public async Task ExplicitManagerAttachmentIsSharedAsync()
    {
        await using ServiceProvider first = CreateProvider();
        await using ServiceProvider second = CreateProvider();
        ResourceManager manager = first.GetRequiredService<ResourceManager>();
        using var graph = new RenderGraphBuilder();
        ResourceRenderGraphImports imports = graph.ImportResources(manager);

        Assert.Same(imports, graph.ImportResources());
        Assert.Same(imports, graph.ImportResources(manager));
        Assert.Throws<ArgumentException>(() => graph.ImportResources(second.GetRequiredService<ResourceManager>()));
        graph.Dispose();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => imports.AcquireAsync(new ResourceKey<CpuValue>("closed")).AsTask());
    }
}
