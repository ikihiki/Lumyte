namespace Lumyte.Maps.Http;

/// <summary>Immutable glyph selection whose only encoded URL segment comes from validated font names.</summary>
public sealed class MapLibreGlyphRequest
{
    private readonly MapLibreGlyphSource _source;

    internal MapLibreGlyphRequest(MapLibreGlyphSource source, string fontStack, int start, Uri uri)
    {
        _source = source;
        FontStack = fontStack;
        Start = start;
        Uri = uri;
    }

    /// <summary>Gets the exact comma-joined font-stack identity expected inside the response.</summary>
    public string FontStack { get; }

    /// <summary>Gets the inclusive256-aligned Unicode range start.</summary>
    public int Start { get; }

    /// <summary>Gets the inclusive range end.</summary>
    public int End => Start + 255;

    /// <summary>Gets the original-scope PBF URL; only the validated font segment may be percent-encoded.</summary>
    public Uri Uri { get; }

    internal void ValidatePolicy(HttpMvtPolicy policy) => _source.ValidatePolicy(policy);
}
