using Lumyte.Maps.Mvt;

namespace Lumyte.Maps.Http;

/// <summary>Immutable all-or-nothing CPU glyph preparation result; no transport or GPU owners are retained.</summary>
public sealed class MapLibreGlyphBatch
{
    internal MapLibreGlyphBatch(MapLibreGlyphRange[] ranges, long retainedBytes)
    {
        Ranges = Array.AsReadOnly(ranges);
        RetainedBytes = retainedBytes;
    }

    /// <summary>Gets decoded ranges in the original finite plan order.</summary>
    public IReadOnlyList<MapLibreGlyphRange> Ranges { get; }

    /// <summary>Gets conservative retained range, plan and result-container charges, excluding active transport scratch.</summary>
    public long RetainedBytes { get; }

    /// <summary>Packs the prepared batch while accounting retained ranges beside all atlas preparation charges.</summary>
    /// <param name="width">Atlas texel width.</param>
    /// <param name="height">Atlas texel height.</param>
    /// <param name="encoding">Explicit application-verified SDF profile; never inferred.</param>
    /// <param name="maxCombinedBytes">Batch retention plus complete atlas preparation budget.</param>
    /// <param name="pixelRatio">Positive source texels per logical pixel.</param>
    /// <param name="cancellationToken">Preparation stop signal.</param>
    /// <returns>Independent CPU atlas; no GPU allocation or upload occurs.</returns>
    public MapLibreGlyphAtlas PrepareAtlas(int width, int height, MapSpriteSdfEncoding encoding, long maxCombinedBytes, float pixelRatio = 1, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        cancellationToken.ThrowIfCancellationRequested();
        if (maxCombinedBytes <= RetainedBytes)
        {
            throw new InvalidOperationException("Glyph batch and atlas preparation budget exceeded.");
        }

        return MapLibreGlyphAtlas.Prepare(Ranges, width, height, encoding, pixelRatio, maxCombinedBytes - RetainedBytes, cancellationToken);
    }
}
