using Lumyte.Graphics.Drawing2D.RenderGraph;

namespace Lumyte.Maps.UI;

/// <summary>Optional per-layer rendering configuration. One tiled map owns one worker and text context.</summary>
public sealed record MapTileLayerOptions
{
    /// <summary>Gets tile preparation and image retention limits.</summary>
    public MapTileViewportOptions Viewport { get; init; } = new();

    /// <summary>Gets the worker's drawing component factory. Defaults to prepared content with GPU scanline geometry.</summary>
    public Func<DrawingPipelineBuilder2D>? CreatePipeline { get; init; }

    /// <summary>Gets the renderer's own GPU storage budget, excluding completed tile images.</summary>
    public long MaxRendererBytes { get; init; } = 768L * 1024 * 1024;

    /// <summary>Gets the optional observer for completed frames. No textures are passed to the observer.</summary>
    public Action<MapTilePresentation>? FrameCompleted { get; init; }
}
