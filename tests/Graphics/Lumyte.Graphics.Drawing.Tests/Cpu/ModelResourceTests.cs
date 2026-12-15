using Lumyte.Execution;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Hosting;
using Lumyte.Graphics.Pipelines;
using Lumyte.Memory.DependencyInjection;
using Lumyte.Resources;
using Lumyte.Resources.DependencyInjection;
using Lumyte.Resources.Graphics;
using Lumyte.Resources.Graphics.Drawing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Graph = Lumyte.Graphics.Pipelines.GraphicsPipelineBuilder;

namespace Lumyte.Graphics.Drawing.Tests;

/// <summary>Checks generic GPU resource definitions publish uploaded meshes and pin graph generations.</summary>
public sealed partial class ModelResourceTests
{
    /// <summary>Checks GPU-only rebuilding reuses CPU streams and leaves existing graph leases pinned.</summary>
    /// <returns>The asynchronous integration check.</returns>
    [Fact]
    public async Task MeshDefinitionRebuildsAndPinsGenerationsAsync()
    {
        var services = new ServiceCollection();
        services.AddMemoryManagement();
        services.AddGraphicsDevice<Factory>(ServiceLifetime.Singleton);
        var cpu = new ResourceKey<ModelMeshData>("model-cpu");
        var gpu = new ResourceKey<GraphicsResource<ModelMesh>>("model-gpu");
        services.AddGraphicsResource(gpu, new ModelMeshDefinition(cpu));
        services.AddResources(builder => builder.UseSource<UnusedSource>()
            .AddSourcePipeline<ModelMeshData, CpuStage>().AddGraphicsResourcePipeline<ModelMesh>());
        services.AddResourceGraphics();
        await using ServiceProvider provider = services.BuildServiceProvider();
        ExecutionRuntime execution = provider.GetRequiredService<ExecutionRuntime>();
        execution.PrepareOnCurrentHost(OwnerPlacement.Host, CpuExecutionMode.ThreadPool, 1, new ExecutionOptions());
        await execution.StartAsync();
        ResourceManager manager = provider.GetRequiredService<ResourceManager>();
        try
        {
            IGraphicsDeviceService devices = provider.GetRequiredService<IGraphicsDeviceService>();
            await devices.InitializeAsync();
            using GraphicsDeviceLease device = await devices.AcquireAsync();
            using ResourceReference<ModelMeshData> cpuReference = await manager.RetainAsync(cpu);
            using ResourceLease<ModelMeshData> originalCpu = cpuReference.Pin();
            using ResourceReference<GraphicsResource<ModelMesh>> reference = await manager.RetainAsync(gpu);
            using var graph = new Graph(device.Device);
            GraphicsResource<ModelMesh> original = graph.ImportResources(manager).Acquire(reference);
            Assert.Equal(3u, original.Value.IndexCount);
            Assert.Equal(IndexFormat.Uint16, original.Value.IndexFormat);
            using (IGraphicsCommandBuffer unused = device.Device.CreateCommandBuffer(new()))
            {
                Assert.Throws<InvalidOperationException>(() => original.Value.RecordInitialUpload(unused));
            }

            Assert.Same(device.Device, original.Device);
            using CompiledGraphicsPipeline plan = graph.Compile();
            GraphicsResourceRuntime runtime = provider.GetRequiredService<GraphicsResourceRuntime>();
            Assert.IsType<ModelTestDevice>(original.Device).Lose();
            await devices.WaitForRetirementAsync(original.Epoch);
            await devices.RecoverAsync();
            ResourceReloadResult result = await manager.RebuildRuntimeAsync([runtime.Id]);
            Assert.Equal(ResourceReloadStatus.Published, result.Status);
            using ResourceLease<GraphicsResource<ModelMesh>> current = reference.Pin();
            Assert.NotSame(original.Value, current.Value.Value);
            Assert.Equal(3UL, original.Value.Vertices.Count);
            Assert.Equal(3UL, current.Value.Value.Vertices.Count);
            Assert.True(current.Value.Epoch > original.Epoch);
            Assert.NotSame(original.Device, current.Value.Device);
            using ResourceLease<ModelMeshData> cpuLease = cpuReference.Pin();
            Assert.Same(originalCpu.Value, cpuLease.Value);
            Assert.Equal(3, cpuLease.Value.Indices16.Length);
        }
        finally
        {
            await manager.DisposeAsync();
            await execution.StopAsync();
        }
    }
}
