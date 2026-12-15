namespace Lumyte.Maps.Http;

/// <summary>Copied finite glyph range demand; no HTTP, cache, bitmap or GPU owners are created.</summary>
public sealed class MapLibreGlyphPlan
{
    internal MapLibreGlyphPlan(MapLibreGlyphRequest[] requests, long metadataBytes)
    {
        Requests = Array.AsReadOnly(requests);
        RetainedMetadataBytes = metadataBytes;
    }

    /// <summary>Gets unique256-codepoint requests in ascending range order.</summary>
    public IReadOnlyList<MapLibreGlyphRequest> Requests { get; }

    /// <summary>Gets conservative source/font/URL/array metadata and optional evaluated-demand retention charges, excluding transport and decode scratch.</summary>
    public long RetainedMetadataBytes { get; }
}
