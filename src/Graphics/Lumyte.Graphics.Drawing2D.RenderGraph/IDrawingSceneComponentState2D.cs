using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Owns one selected component's scene preparation under renderer storage and completion.</summary>
internal interface IDrawingSceneComponentState2D : IGraphicsRendererRetainedState
{
    /// <summary>Appends selected entries while retaining all registered entries in the source.</summary>
    /// <param name="builder">The common receiving pipeline.</param>
    /// <param name="source">The guarded component projection.</param>
    /// <param name="target">The borrowed destination.</param>
    /// <param name="resources">The borrowed drawing services.</param>
    /// <param name="caps">The immutable device capabilities.</param>
    /// <param name="token">Cancels preparation.</param>
    /// <param name="select">Optional selection of entries to draw in this ordered segment.</param>
    void Append(GraphicsPipelineBuilder builder, DrawingComponentScene2D source, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps caps, CancellationToken token, Predicate<DrawingSceneEntry2D>? select = null);
}
