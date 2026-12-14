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
