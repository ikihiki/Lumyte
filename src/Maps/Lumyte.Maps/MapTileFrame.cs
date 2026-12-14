using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;

namespace Lumyte.Maps;

/// <summary>Borrowed placements and a snapshot of current tile preparation progress.</summary>
public sealed class MapTileFrame
{
    internal MapTileFrame()
    {
    }

    /// <summary>Gets clipped device-pixel placements, including zoom fallback first and repeated worlds.</summary>
    /// <remarks>Complete presentation before advancing again or disposing the viewport.</remarks>
    public ReadOnlyMemory<DrawingImagePlacement2D> Images { get; internal set; }

    /// <summary>Gets the number of visible source tiles, including pending acquisitions.</summary>
    public int VisibleCount { get; internal init; }

    /// <summary>Gets the number of visible tiles with a complete image at current settings.</summary>
    public int ReadyCount { get; internal init; }

    /// <summary>Gets the number of visible tiles currently blocked by the command or image cache budget.</summary>
    public int BudgetLimitedCount { get; internal init; }

    /// <summary>Gets a value indicating whether every visible tile is ready.</summary>
    public bool IsComplete { get; internal init; }

    /// <summary>Gets a value indicating whether the current generation contains only preview geometry.</summary>
    public bool IsPreview { get; internal init; }

    /// <summary>Gets the number of visible tiles backed by a retained geometry texture.</summary>
    public int ReusedGeometryCount { get; internal init; }

    /// <summary>Gets the number of visible images containing GPU-composited geometry and labels.</summary>
    public int CompositedCount { get; internal init; }

    /// <summary>Gets the first visible source or preparation error.</summary>
    public Exception? Error { get; internal init; }

    /// <summary>Gets the number of accepted labels on current ready tiles.</summary>
    public int Labels { get; internal init; }

    /// <summary>Gets the number of rasterized regions on current ready tiles.</summary>
    public int Regions { get; internal init; }

    /// <summary>Gets the number of active command and image producers, including prefetch.</summary>
    public int Pending { get; internal init; }

    /// <summary>Gets the number of command builds in this generation.</summary>
    public long CommandBuilds { get; internal init; }

    /// <summary>Gets the number of image renders started in this generation.</summary>
    public long Renders { get; internal init; }

    /// <summary>Gets the number of renders started for already visible tiles.</summary>
    public long VisibleRenders { get; internal init; }

    /// <summary>Gets the number of completed images retained in the current ring.</summary>
    public int RetainedCount { get; internal init; }

    /// <summary>Gets the charge for completed images in the current ring.</summary>
    public long ImageBytes { get; internal init; }

    /// <summary>Gets the retained command charge in the current generation.</summary>
    public long CommandBytes { get; internal init; }

    /// <summary>Gets the reservation for unfinished command builds.</summary>
    public long ReservedBytes { get; internal init; }

    /// <summary>Gets the duration of the most recent command build in milliseconds.</summary>
    public double PreparationMilliseconds => Preparation?.Milliseconds ?? 0;

    /// <summary>Gets the source tile of the last completed command build.</summary>
    public MapTileId? PreparedTile => Preparation?.Tile;

    /// <summary>Gets time resolving tile-local styles and shaping names for the last build.</summary>
    public double StyleMilliseconds => Preparation?.StyleMilliseconds ?? 0;

    /// <summary>Gets time the last build waited for exclusive access to the shared text context.</summary>
    public double AtlasAccessWaitMilliseconds => Preparation?.AccessMilliseconds ?? 0;

    /// <summary>Gets the most recent text preparation statistics.</summary>
    public TextDrawingStatistics2D Text => Preparation?.Text ?? default;

    internal TileStatistics? Preparation { get; init; }

    /// <summary>Copies the progress counters without keeping borrowed images alive.</summary>
    /// <returns>Statistics safe to keep across frames.</returns>
    public MapTileFrame Statistics() => WithImages(default);

    internal MapTileFrame WithImages(ReadOnlyMemory<DrawingImagePlacement2D> images)
    {
        var snapshot = (MapTileFrame)MemberwiseClone();
        snapshot.Images = images;
        return snapshot;
    }

    internal sealed record TileStatistics(MapTileId Tile, TextDrawingStatistics2D Text, double Milliseconds, double StyleMilliseconds, double AccessMilliseconds);
}
