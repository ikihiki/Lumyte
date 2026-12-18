using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Maps.UI;

/// <summary>Optional per-layer rendering configuration. One tiled map owns one worker and text context.</summary>
public sealed record MapTileLayerOptions
{
    /// <summary>Gets tile preparation and image retention limits.</summary>
    public MapTileViewportOptions Viewport { get; init; } = new();

    /// <summary>Gets direct Drawing2D renderer retention limits, separate from the tile-image budget.</summary>
    public DrawingRetentionOptions2D RendererRetention { get; init; } = new();

    /// <summary>Gets the optional observer for completed frames. No textures are passed to the observer.</summary>
    public Action<MapTilePresentation>? FrameCompleted { get; init; }
}
