using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Hosting;
using Lumyte.Graphics.Pipelines;
using Lumyte.Memory;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using RenderGraphBuilder = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

namespace Lumyte.Resources.Graphics.Tests;

/// <summary>Verifies shader loading, device recovery and graph-owned resource generations.</summary>
public sealed partial class ShaderResourceTests
{
    /// <summary>Plans pin old shaders through recording and GPU completion; recovery reuses CPU artifacts.</summary>
    /// <returns>Completion of generation, retirement and ownership checks.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task GraphRetainsShaderUntilCompletionAndRecoveryReusesArtifactAsync()
    {
        var state = new GraphicsTestState();
        var services = new ServiceCollection();
        services.AddSingleton(state);
        services.AddMemoryManagement();
        services.AddGraphicsDevice<TestFactory>(ServiceLifetime.Singleton);
        services.AddResources(builder => builder.UseSource<ShaderSource>().AddShaderPipeline());
        services.AddResourceGraphics();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using ResourceExecutionHost execution = await ResourceExecutionHost.StartAsync(provider);
        IGraphicsDeviceService devices = provider.GetRequiredService<IGraphicsDeviceService>();
        await devices.InitializeAsync();
        ResourceManager manager = provider.GetRequiredService<ResourceManager>();
        var key = new ResourceKey<GraphicsShaderResource>("shader");
        using ResourceReference<GraphicsShaderResource> reference = await manager.RetainAsync(key);
        using var graph = new RenderGraphBuilder(state.Devices[0]);
        ResourceRenderGraphImports imports = graph.ImportResources(manager);
        using ResourceSnapshot snapshot = manager.CaptureSnapshot();
        GraphicsShaderResource old = imports.Acquire(snapshot, reference.Handle);
        snapshot.Dispose();
        TestShader shader = Assert.IsType<TestShader>(old.Shader);
        ShaderArtifact artifact = shader.Artifact;
        using CompiledGraphicsPipeline plan = graph.Compile();
        graph.Dispose();
        reference.Dispose();
        Assert.Equal(0, await manager.TrimAsync());
        using var commands = new TestGraphCommands();
        plan.Record(commands);
        commands.Finish();
        commands.Submit();
        Assert.Throws<InvalidOperationException>(() => plan.Dispose());
        Assert.False(shader.Disposed);
        commands.Complete();
        state.Devices[0].Lose();
        await devices.RecoverAsync();
        await manager.RebuildRuntimeAsync([provider.GetRequiredService<GraphicsResourceRuntime>().Id]);
        using ResourceReference<GraphicsShaderResource> currentReference = await manager.RetainAsync(key);
        using ResourceLease<GraphicsShaderResource> current = currentReference.Pin();
        Assert.Same(artifact, current.Value.Shader.Artifact);
        Assert.NotSame(old.Device, current.Value.Device);
        plan.Dispose();
        await manager.TrimAsync();
        Assert.True(shader.Disposed);
        current.Dispose();
        currentReference.Dispose();
        await manager.TrimAsync();
    }

    /// <summary>A lost device invalidates retained generations before graph recording.</summary>
    /// <returns>Completion of stale-input rejection and cleanup.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task InvalidatedGraphInputIsRejectedBeforeRecordingAsync()
    {
        var state = new GraphicsTestState();
        var services = new ServiceCollection();
        services.AddSingleton(state);
        services.AddMemoryManagement();
        services.AddGraphicsDevice<TestFactory>(ServiceLifetime.Singleton);
        services.AddResources(builder => builder.UseSource<ShaderSource>().AddShaderPipeline());
        services.AddResourceGraphics();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using ResourceExecutionHost execution = await ResourceExecutionHost.StartAsync(provider);
        IGraphicsDeviceService devices = provider.GetRequiredService<IGraphicsDeviceService>();
        await devices.InitializeAsync();
        ResourceManager manager = provider.GetRequiredService<ResourceManager>();
        using var graph = new RenderGraphBuilder();
        ResourceRenderGraphImports imports = graph.ImportResources(manager);
        _ = await imports.AcquireAsync(new ResourceKey<GraphicsShaderResource>("shader"));
        using CompiledGraphicsPipeline plan = graph.Compile();
        state.Devices[0].Lose();
        using var commands = new TestGraphCommands();
        Assert.Throws<ResourceUnavailableException>(() => plan.Record(commands));
        plan.Dispose();
        await manager.TrimAsync();
    }

    /// <summary>Texture imports keep the manager-owned allocation alive until the compiled plan is released.</summary>
    /// <returns>Completion of typed texture import and ownership checks.</returns>
    [Trait("Execution", "Integration")]
    [Fact]
    public async Task TextureImportTransfersItsLeaseToTheCompiledPlanAsync()
    {
        var services = new ServiceCollection();
        services.AddMemoryManagement();
        services.AddResources(builder => builder.UseSource<ShaderSource>().AddSourcePipeline<IGraphicsTexture, TextureStage>());
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using ResourceExecutionHost execution = await ResourceExecutionHost.StartAsync(provider);
        ResourceManager manager = provider.GetRequiredService<ResourceManager>();
        using var graph = new RenderGraphBuilder();
        ResourceRenderGraphImports imports = graph.ImportResources(manager);
        GraphicsPipelineTexture texture = await imports.ImportTextureAsync(new("texture"), TextureState.Sampled, default);
        graph.MarkOutput(texture);
        using CompiledGraphicsPipeline plan = graph.Compile();
        graph.Dispose();
        Assert.Equal(0, await manager.TrimAsync());
        using var commands = new TestGraphCommands();
        plan.Record(commands);
        Texture value = Assert.IsType<Texture>(plan.GetTexture(texture));
        Assert.False(value.Disposed);
        commands.Complete();
        plan.Dispose();
        Assert.Equal(1, await manager.TrimAsync());
        Assert.True(value.Disposed);
    }

    /// <summary>A loaded shader commits its resident bytes and reports them when reclaimed.</summary>
    /// <param name="lengthKnown">Whether the source exposes its byte length before reading.</param>
    /// <returns>Completion of successful allocation and reclamation accounting.</returns>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ShaderMemoryIsCommittedAndReclaimedAsync(bool lengthKnown)
    {
        byte[] binary = Artifact().GetBinary();
        var services = new ServiceCollection();
        services.AddMemoryManagement();
        services.AddSingleton(new MemorySource(binary, lengthKnown));
        services.AddResources(builder => builder.UseSource<MemorySource>().AddSourcePipeline<ShaderArtifact, ShaderArtifactStage>());
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using ResourceExecutionHost execution = await ResourceExecutionHost.StartAsync(provider);
        ResourceManager manager = provider.GetRequiredService<ResourceManager>();
        IMemoryManager memory = provider.GetRequiredService<IMemoryManager>();
        using (ResourceReference<ShaderArtifact> reference = await manager.RetainAsync(new ResourceKey<ShaderArtifact>("shader")))
        using (ResourceLease<ShaderArtifact> lease = reference.Pin())
        {
            Assert.Equal(binary.Length, lease.Value.BinaryLength);
            MemorySnapshot loaded = memory.GetSnapshot(new("cpu"));
            Assert.Equal((ulong)binary.Length, loaded.CommittedBytes);
            Assert.Equal(0UL, loaded.ReservedBytes);
        }

        Assert.Equal((ulong)binary.Length, await memory.ReclaimAsync(new("cpu"), (ulong)binary.Length));
        MemorySnapshot reclaimed = memory.GetSnapshot(new("cpu"));
        Assert.Equal(0UL, reclaimed.CommittedBytes);
        Assert.Equal(0UL, reclaimed.ReservedBytes);
    }

    /// <summary>A malformed binary returns both build buffers and the reserved resident budget.</summary>
    /// <param name="lengthKnown">Whether the source exposes its byte length before reading.</param>
    /// <returns>Completion of failed shader creation cleanup.</returns>
    [Trait("Execution", "Integration")]
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InvalidShaderReturnsAllMemoryReservationsAsync(bool lengthKnown)
    {
        var services = new ServiceCollection();
        services.AddMemoryManagement();
        services.AddSingleton(new MemorySource([1, 2, 3], lengthKnown));
        services.AddResources(builder => builder.UseSource<MemorySource>().AddSourcePipeline<ShaderArtifact, ShaderArtifactStage>());
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using ResourceExecutionHost execution = await ResourceExecutionHost.StartAsync(provider);
        ResourceManager manager = provider.GetRequiredService<ResourceManager>();
        await Assert.ThrowsAsync<ArgumentException>(() => manager.RetainAsync(new ResourceKey<ShaderArtifact>("broken")).AsTask());
        MemorySnapshot released = provider.GetRequiredService<IMemoryManager>().GetSnapshot(new("cpu"));
        Assert.Equal(0UL, released.CommittedBytes);
        Assert.Equal(0UL, released.ReservedBytes);
    }
}
