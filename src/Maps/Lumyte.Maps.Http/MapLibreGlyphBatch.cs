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
}
