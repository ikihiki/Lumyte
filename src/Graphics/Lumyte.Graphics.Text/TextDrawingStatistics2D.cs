namespace Lumyte.Graphics.Text;

/// <summary>Snapshots text-owned preparation work between sequential context operations.</summary>
public readonly record struct TextDrawingStatistics2D
{
    /// <summary>Gets completed Unicode-range atlas generations.</summary>
    public long Generations { get; init; }

    /// <summary>Gets reusable glyph lookup hits.</summary>
    public long CacheHits { get; init; }

    /// <summary>Gets path glyph uses, counted when resolving recordings.</summary>
    public long Fallbacks { get; init; }

    /// <summary>Gets transferred texel bytes.</summary>
    public long UploadedBytes { get; init; }

    /// <summary>Gets completed atlas upload submissions.</summary>
    public long UploadSubmissions { get; init; }

    /// <summary>Gets the number of texture regions copied by completed uploads.</summary>
    public long UploadCopies { get; init; }

    /// <summary>Gets reserved upload staging bytes, separate from atlas storage.</summary>
    public long StagingBytes { get; init; }

    /// <summary>Gets generating or transferring Unicode blocks.</summary>
    public int PendingBlocks { get; init; }

    /// <summary>Gets fully transferred atlas glyphs.</summary>
    public int ResidentGlyphs { get; init; }

    /// <summary>Gets allocated physical textures that each hold one or more Unicode blocks.</summary>
    public int Pages { get; init; }

    /// <summary>Gets ready Unicode blocks containing pre-rasterized coverage.</summary>
    public int CoverageBlocks { get; init; }

    /// <summary>Gets retained and generating image bytes.</summary>
    public long CpuBytes { get; init; }

    /// <summary>Gets physical atlas bytes.</summary>
    public long GpuBytes { get; init; }

    /// <summary>Gets rebuilt ordinary text recordings.</summary>
    public long RunBuilds { get; init; }
}
