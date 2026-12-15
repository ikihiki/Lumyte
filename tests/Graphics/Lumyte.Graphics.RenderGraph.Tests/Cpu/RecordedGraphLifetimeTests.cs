using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Checks recording, culling and owned view retirement without native APIs.</summary>
public sealed partial class RecordedGraphLifetimeTests
{
    /// <summary>Owned views and textures remain live until recording completes, with unused allocations culled.</summary>
    [Fact]
    public void LayerViewsRetireBeforeTheirTextureAfterCompletion()
    {
        var device = new TestDevice();
        using var graph = new GraphicsPipelineBuilder(device);
        GraphicsPipelineTexture texture = graph.CreateTexture(new()
        {
            Width = 4,
            Height = 3,
            ArrayLayers = 2,
            Format = TextureFormat.Rgba8Unorm,
            Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource,
        });
        GraphicsPipelineTexture unused = graph.CreateTexture(new()
        {
            Width = 4,
            Height = 3,
            Format = TextureFormat.Rgba8Unorm,
            Usage = TextureUsage.CopyDestination,
        });
        var views = new List<IGraphicsTextureView>();
        for (uint layer = 0; layer < 2; layer++)
        {
            uint selected = layer;
            graph.AddPass($"layer-{layer}", context => views.Add(context.CreateTextureView(texture, new() { BaseArrayLayer = selected, ArrayLayerCount = 1 })))
                .UseTexture(texture, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite));
        }

        graph.AddPass("unused", _ => throw new InvalidOperationException("Culled work must never execute."))
            .UseTexture(unused, TextureState.CopyDestination, new(PipelineStage.Copy, ResourceAccess.CopyWrite));
        graph.ExportTexture(texture, TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead));
        using CompiledGraphicsPipeline plan = graph.Compile();
        Assert.Equal(new[] { "layer-0", "layer-1" }, plan.PassNames);
        Assert.Equal(new[] { "unused" }, plan.CulledPassNames);
        Assert.Equal(0, device.Textures);
        using var commands = new RecordingCommands();
        plan.Record(commands);
        Assert.Equal(1, device.Textures);
        Assert.Equal(2, views.Count);
        Assert.Same(views[0].Texture, views[1].Texture);
        Assert.Equal(0u, views[0].Info.BaseArrayLayer);
        Assert.Equal(1u, views[1].Info.BaseArrayLayer);
        Assert.Empty(device.Lifetime);
        Assert.Throws<InvalidOperationException>(plan.Dispose);
        commands.Complete();
        plan.Dispose();
        Assert.Equal(new[] { "view", "view", "texture" }, device.Lifetime);
        plan.Dispose();
        Assert.Equal(3, device.Lifetime.Count);
    }
}
