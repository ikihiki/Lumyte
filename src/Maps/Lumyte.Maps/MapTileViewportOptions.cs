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

    /// <summary>Gets a value indicating whether the worker renders without frame submission notifications, for example in a headless host.</summary>
    public bool Unpaced { get; init; }

    /// <summary>Gets the local completed-image cache cap per zoom generation; MaxTotalImageBytes also bounds producers and retired frame pins.</summary>
    public long MaxImageBytes { get; init; } = 256L * 1024 * 1024;

    /// <summary>Gets the hard combined logical image charge bound across generations, producers and outstanding frame reads.</summary>
    public long MaxTotalImageBytes { get; init; } = 768L * 1024 * 1024;

    /// <summary>Gets the number of offscreen tiles retained on each side, expanded to cover session prefetch.</summary>
    public int RetentionRadius { get; init; } = 3;

    /// <summary>Gets the cooperative owner-thread budget for collecting and dispatching work on each advance.</summary>
    public TimeSpan AdvanceBudget { get; init; } = TimeSpan.FromMilliseconds(2);
}
