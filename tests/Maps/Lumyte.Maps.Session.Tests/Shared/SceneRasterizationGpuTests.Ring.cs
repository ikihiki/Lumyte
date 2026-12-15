using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks compositing of completed virtual scroll images.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    private sealed class ParentClipDefinition(DrawingImageCompositor2D compositor, Rect2D parent) : IGraphicsPipelineDefinition<(DrawingTarget2D Target, DrawingImagePlacement2D[] Images)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingTarget2D Target, DrawingImagePlacement2D[] Images) input, CancellationToken cancellationToken = default)
        {
            // An empty parent still clears the target when requested and leaves loaded pixels untouched.
            compositor.AppendImages(builder, input.Target, input.Images, default);
            DrawingTarget2D overlay = input.Target with { LoadOp = AttachmentLoadOp.Load };
            compositor.AppendImages(builder, overlay, input.Images, parent);
            compositor.AppendImages(builder, overlay, input.Images, new(12, 6, 0, 20));
        }
    }

    private sealed class ImageBatchDefinition(DrawingImageCompositor2D compositor) : IGraphicsPipelineDefinition<(DrawingTarget2D Target, DrawingImagePlacement2D[] Images)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingTarget2D Target, DrawingImagePlacement2D[] Images) input, CancellationToken cancellationToken = default)
        {
            compositor.AppendImages(builder, input.Target, ReadOnlyMemory<DrawingImagePlacement2D>.Empty);
            compositor.AppendImages(builder, input.Target with { LoadOp = AttachmentLoadOp.Load }, input.Images);
        }
    }
}
