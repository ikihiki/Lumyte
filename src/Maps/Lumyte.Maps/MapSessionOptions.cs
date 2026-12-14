namespace Lumyte.Maps;

/// <summary>Bounded local finite-set session admission settings.</summary>
public sealed record MapSessionOptions
{
    /// <summary>Gets a value indicating whether the supplied finite tile universe is selected by viewport and integer source zoom.</summary>
    /// <remarks>True selects visible known tiles first and retains adopted tiles until disposal. Virtualization can request neighboring tiles as well.</remarks>
    public bool SelectVisibleTiles { get; init; }

    /// <summary>Gets a value indicating whether viewport-driven content preparation and nearby retention are enabled.</summary>
    /// <remarks>Applies to spatial and viewport-selected sessions. A zero drawing budget still allows prefetch when a separate adapter owns the commands.</remarks>
    public bool VirtualizeDrawingContent { get; init; }

    /// <summary>Gets the maximum adopted, in-flight and retiring tile slots in spatial sessions.</summary>
    public int MaxResidentTiles { get; init; } = 64;

    /// <summary>Gets the spatial prefetch ring radius in tiles; zero disables prefetch.</summary>
    public int PrefetchRadius { get; init; } = 1;

    /// <summary>Gets the maximum prefetch candidates admitted after visible and fallback demand.</summary>
    public int MaxPrefetchTiles { get; init; } = 8;

    /// <summary>Gets the maximum same-content ancestor levels requested and used for fallback.</summary>
    public int MaxFallbackDepth { get; init; } = 1;

    /// <summary>Gets the maximum finite input count or spatial demand candidates per camera update.</summary>
    public int MaxPendingTiles { get; init; } = 128;

    /// <summary>Gets the maximum terminally-owned retain operations.</summary>
    public int MaxInFlightTiles { get; init; } = 4;

    /// <summary>Gets completion slots reserved before dispatch.</summary>
    public int MaxCompletedTiles { get; init; } = 4;

    /// <summary>Gets the adoption limit per Advance.</summary>
    public int MaxPublicationsPerAdvance { get; init; } = 2;

    /// <summary>Gets the conservative CPU conversion reservation for direct recording. Tile images use <see cref="MapTileViewportOptions.MaxTileCommandBytes"/>.</summary>
    public long MaxRecordingCpuBytes { get; init; } = 64 * 1024 * 1024;

    /// <summary>Gets the maximum isolated opacity/blend groups per record; physical offscreen capacity is additionally the host graph's responsibility.</summary>
    public int MaxOpacityLayers { get; init; } = 16;

    /// <summary>Gets total logical viewport pixels admitted across opacity/blend groups; not a DPI-adjusted native byte claim.</summary>
    public long MaxOpacityLayerLogicalPixels { get; init; } = 16777216;

    /// <summary>Gets a value indicating whether eligible unprepared tile/style contents wait for asynchronous preparation instead of synchronous recording.</summary>
    /// <remarks>Available prepared ancestor content may be used under the owning tile's clip. Failed or unadmitted optional preparation uses ordinary recording. Labels keep their existing placement path.</remarks>
    public bool DeferUnpreparedTileDrawing { get; init; }

    /// <summary>Gets the per-layer command and precomputation budget. Zero disables retention. Tile images use <see cref="MapTileViewportOptions.MaxCommandBytes"/>.</summary>
    public long MaxRetainedDrawingCpuBytes { get; init; } = 64 * 1024 * 1024;

    /// <summary>Gets the CPU storage and build reservation budget.</summary>
    public long MaxResidentCpuBytes { get; init; } = 128 * 1024 * 1024;

    /// <summary>Gets the maximum label/symbol candidates reserved before recording; at most 65,536.</summary>
    public int MaxLabelCandidates { get; init; } = 4096;

    /// <summary>Gets the maximum accepted labels for session-wide recording. Tile images use <see cref="MapTileViewportOptions.MaxLabelsPerTile"/>.</summary>
    public int MaxLabels { get; init; } = 1024;
}
