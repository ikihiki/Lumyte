namespace Lumyte.Maps;

/// <summary>Controls the tile-local caches. Source acquisition and prefetch use <see cref="MapSessionOptions"/>.</summary>
public sealed record MapTileViewportOptions
{
    /// <summary>Gets the total command budget per zoom generation, including in-flight reservations and excluding the shared text atlas.</summary>
    public long MaxCommandBytes { get; init; } = 768L * 1024 * 1024;

    /// <summary>Gets the hard command limit for one tile, independent of the generation's shared CPU budget.</summary>
    public long MaxTileCommandBytes { get; init; } = MapSession.MaxDrawingTileBytes;

    /// <summary>Gets the number of accepted labels per tile. Session-wide recording uses <see cref="MapSessionOptions.MaxLabels"/>.</summary>
    public int MaxLabelsPerTile { get; init; } = 512;

    /// <summary>Gets the maximum concurrent tile preparations. Label callbacks must support
    /// concurrent use above one. Atlas access and image rendering remain serialized.</summary>
    public int MaxConcurrentBuilds { get; init; } = 1;

    /// <summary>Gets an optional filter for geometry to show before the initial labeled tiles.
    /// Only applies to opaque styles. The full style replaces each preview image as it becomes ready.</summary>
    public Func<MapStyleLayer, bool>? PreviewGeometry { get; init; }

    /// <summary>Gets a value indicating whether to retain initial geometry and composite trailing
    /// labels as transparent tiles. Requires an opaque style with all labels last. Takes precedence
    /// over PreviewGeometry and can change antialiasing through intermediate texture sampling.</summary>
    public bool SeparateInitialLabels { get; init; }

    /// <summary>Gets a value indicating whether to composite initial labels into a single GPU tile
    /// when the rasterizer supports it. Implies SeparateInitialLabels.</summary>
    public bool CompositeInitialLabels { get; init; }

    /// <summary>Gets the number of sequential tile regions admitted per foreground submission.
    /// Each tile waits for a fresh submission. The default is one. Ignored when <see cref="Unpaced"/> is enabled.</summary>
    public int MaxRegionsPerFrame { get; init; } = 1;

    /// <summary>Gets a value indicating whether the worker renders without frame submission notifications, for example in a headless host.</summary>
    public bool Unpaced { get; init; }

    /// <summary>Gets the maximum charge for completed GPU images per ring, excluding the in-flight image.</summary>
    public long MaxImageBytes { get; init; } = 256L * 1024 * 1024;

    /// <summary>Gets the number of offscreen tiles retained on each side, expanded to cover session prefetch.</summary>
    public int RetentionRadius { get; init; } = 3;

    /// <summary>Gets the cooperative owner-thread budget for collecting and dispatching work on each advance.</summary>
    public TimeSpan AdvanceBudget { get; init; } = TimeSpan.FromMilliseconds(2);
}
