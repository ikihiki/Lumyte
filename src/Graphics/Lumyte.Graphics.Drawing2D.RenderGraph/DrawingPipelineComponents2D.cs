namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Reusable component definitions; every renderer owns its own preparation and native resources.</summary>
public static class DrawingPipelineComponents2D
{
    /// <summary>Gets generic retained batching for externally prepared distance-image commands.</summary>
    public static DrawingPipelineComponent2D PreparedContent { get; } = new((owner, policy) => new DrawingPacketSceneState2D(owner, policy));

    /// <summary>Gets the standard analytic preparation, transfer and drawing component.</summary>
    public static DrawingPipelineComponent2D Standard { get; } = new(DrawingPipelineBuilder2D.Standard);

    /// <summary>Gets scanline fills and GPU patch strokes, with ordered standard fallback for unsupported input.</summary>
    /// <remarks>Immediate native preparation requires session-owned execution. Unchanged solid raster layers can be reused on supported render targets. Layered input uses the standard layer components.</remarks>
    public static DrawingPipelineComponent2D GpuScanline { get; } = new(owner => new DrawingRasterCacheSceneState2D(owner));

    /// <summary>Creates scanline fills with physical screen tiles for ordered coverage resolve.</summary>
    /// <param name="tiling">Tile dimensions and bounded plan storage.</param>
    /// <returns>A component with retained geometry and screen-partitioned fill composition.</returns>
    /// <remarks>Crossings and coverage masks retain their original raster grid. Strokes and fallback commands retain their selected components.</remarks>
    public static DrawingPipelineComponent2D CreateGpuScanline(DrawingTilingOptions2D tiling)
    {
        ArgumentNullException.ThrowIfNull(tiling);
        tiling.Validate();
        return new(owner => new DrawingRasterCacheSceneState2D(owner, new DrawingScanlineSceneState(owner, tiling)));
    }

    /// <summary>Creates scanline fills and GPU patch strokes with optional local coverage masks.</summary>
    /// <param name="maxCachedCoverageBytes">Shared budget for fill and stroke masks, dispatch storage and bookkeeping, from zero to 64 MiB.</param>
    /// <param name="tiling">Optional physical screen tiles for ordered coverage resolve.</param>
    /// <returns>A component retaining completed local masks with their prepared CPU assets.</returns>
    /// <remarks>Storage is also charged to the session resident budget. Reserve sufficient session headroom for other components and graph resources; zero preserves scratch-only behavior. Unsupported fills and strokes keep their existing components.</remarks>
    public static DrawingPipelineComponent2D CreateGpuScanline(long maxCachedCoverageBytes, DrawingTilingOptions2D? tiling = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxCachedCoverageBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxCachedCoverageBytes, 64L * 1024 * 1024);
        tiling?.Validate();
        return new(owner => new DrawingRasterCacheSceneState2D(owner, new DrawingScanlineSceneState(owner, tiling, maxCachedCoverageBytes)));
    }
}
