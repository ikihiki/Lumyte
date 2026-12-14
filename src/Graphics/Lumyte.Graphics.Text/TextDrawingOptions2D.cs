namespace Lumyte.Graphics.Text;

/// <summary>Bounds text-owned glyph generation and atlas storage.</summary>
public sealed record TextDrawingOptions2D
{
    /// <summary>Gets a value indicating whether normal text uses MTSDF; false retains path rendering for comparison.</summary>
    public bool UseDistanceFields { get; init; } = true;

    /// <summary>Gets the context-wide rendering quality. A style may override it.</summary>
    public TextRenderingQuality2D Quality { get; init; } = TextRenderingQuality2D.Auto;

    /// <summary>Gets the power-of-two count of scalar slots in one Unicode range.</summary>
    public int UnicodeBlockSize { get; init; } = 32;

    /// <summary>Gets the maximum physical cell dimension; larger text is drawn as paths.</summary>
    public int MaxCellSize { get; init; } = 128;

    /// <summary>Gets the preferred maximum edge of shared atlas pages in texels. Larger blocks get their own texture.</summary>
    public int AtlasPageSize { get; init; } = 1024;

    /// <summary>Gets the atlas capacity in bytes.</summary>
    public long MaxGpuBytes { get; init; } = 64 * 1024 * 1024;

    /// <summary>Gets the combined retained and generating CPU image capacity.</summary>
    public long MaxCpuBytes { get; init; } = 64 * 1024 * 1024;

    /// <summary>Gets the maximum number of concurrent generation workers.</summary>
    public int MaxConcurrentGenerations { get; init; } = 2;

    /// <summary>Gets the transfer byte limit of one advance.</summary>
    public int MaxUploadBytesPerFrame { get; init; } = 1024 * 1024;

    /// <summary>Gets the retained text recording count limit.</summary>
    public int MaxRecordings { get; init; } = 4096;

    /// <summary>Gets the packet cache pruning threshold, checked before recording a new run.</summary>
    public int PacketCacheThreshold { get; init; } = 16384;

    /// <summary>Gets the maximum number of retained Unicode block requests.</summary>
    public int MaxUnicodeBlocks { get; init; } = 8192;
}
