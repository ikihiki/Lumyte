using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Masks child paint with a single- or multi-channel signed distance field.</summary>
/// <summary>Masks child paint with reconstructed distance or a precomputed coverage channel.</summary>
/// <param name="Pattern">The borrowed atlas region and source-texel to local transform.</param>
/// <param name="DistanceRange">The encoded distance range, ignored for precomputed coverage.</param>
/// <param name="Mode">The distance channel interpretation, ignored for precomputed coverage.</param>
/// <param name="Child">The paint masked by reconstructed coverage.</param>
public sealed record DistanceFieldPaintNode2D(ImagePattern2D Pattern, float DistanceRange, DistanceFieldMode2D Mode, PaintNode2D Child) : PaintNode2D
{
    /// <summary>Gets the normalized zero-distance contour, strictly between zero and one.</summary>
    public float Contour { get; init; } = 0.5f;

    /// <summary>Gets the source-texel transition half-width; zero keeps native antialiasing only.</summary>
    public float Feather { get; init; }

    /// <summary>Gets the directly sampled channel, or null for reconstructed distance.</summary>
    public CoverageChannel2D? CoverageChannel { get; internal init; }

    internal float NormalizedOutset { get; init; }

    internal DistanceFieldBoundary2D Boundary { get; init; }

    internal bool ImmutableSource { get; init; }

    internal IGraphicsSampler? Sampler { get; init; }
}
