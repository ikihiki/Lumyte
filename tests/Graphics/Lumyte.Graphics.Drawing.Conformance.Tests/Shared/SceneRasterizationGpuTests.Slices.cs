using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks preparation submitted over multiple frames.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    private sealed class PartialCompositeDefinition(DrawingImageCompositor2D compositor) : IGraphicsPipelineDefinition<(IGraphicsTexture Image, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (IGraphicsTexture Image, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
        {
            Rect2D extent = new(0, 0, 48, 32);
            compositor.AppendTo(builder, input.Image, input.Target, extent, new(50, 50, 1, 1));
            compositor.AppendCompletedRegions(builder, input.Image, input.Target with { LoadOp = AttachmentLoadOp.Load }, new ScissorRect[] { new(0, 0, 24, 32) });
        }
    }

    private sealed class TileDefinition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources)
        : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Lease, DrawingTarget2D Tile, DrawingTarget2D Destination, ScissorRect Region, HashSet<DrawingNodeId2D> Nodes)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Lease, DrawingTarget2D Tile, DrawingTarget2D Destination, ScissorRect Region, HashSet<DrawingNodeId2D> Nodes) input, CancellationToken cancellationToken = default)
            => renderer.AppendTile(builder, input.Lease, input.Tile, input.Destination, input.Region, input.Nodes, resources, cancellationToken);
    }

    private sealed class SliceDefinition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Lease, DrawingTarget2D Target, Range Entries)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Lease, DrawingTarget2D Target, Range Entries) input, CancellationToken cancellationToken = default)
            => renderer.AppendSampleable(builder, input.Lease, input.Target, resources, input.Entries, cancellationToken);
    }

    private sealed class CompositeDefinition(DrawingImageCompositor2D compositor) : IGraphicsPipelineDefinition<(IGraphicsTexture Image, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (IGraphicsTexture Image, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
            => compositor.AppendTo(builder, input.Image, input.Target, new(4, 2, 48, 32), new(8, 5, 40, 27));
    }
}
