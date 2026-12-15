using System.Collections.Immutable;

namespace Lumyte.Maps.Mvt;

/// <summary>Immutable bounded CPU glyph-range snapshot independent of protobuf input and native resources.</summary>
public sealed class MapLibreGlyphRange
{
    internal MapLibreGlyphRange(string fontStack, int start, ImmutableArray<MapLibreGlyph> glyphs, long retainedBytes, long peakBuildBytes)
    {
        FontStack = fontStack;
        Start = start;
        Glyphs = glyphs;
        RetainedBytes = retainedBytes;
        PeakBuildBytes = peakBuildBytes;
    }

    /// <summary>Gets the exact validated font-stack identity.</summary>
    public string FontStack { get; }

    /// <summary>Gets the inclusive256-aligned range start.</summary>
    public int Start { get; }

    /// <summary>Gets the inclusive range end.</summary>
    public int End => Start + 255;

    /// <summary>Gets at most256 unique glyphs in source order; absent glyphs are not synthesized.</summary>
    public ImmutableArray<MapLibreGlyph> Glyphs { get; }

    /// <summary>Gets conservative retained managed snapshot charges, not process RSS or font engine storage.</summary>
    public long RetainedBytes { get; }

    /// <summary>Gets input plus cumulative decoder allocation charges including scratch.</summary>
    public long PeakBuildBytes { get; }
}
