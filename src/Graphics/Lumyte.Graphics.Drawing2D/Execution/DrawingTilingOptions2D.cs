namespace Lumyte.Graphics.Drawing2D;

/// <summary>Bounds physical-pixel execution tiles without changing the sample grid.</summary>
public sealed record DrawingTilingOptions2D
{
    /// <summary>Gets the positive tile edge length in physical pixels.</summary>
    public int TileSizePixels { get; init; } = 256;

    /// <summary>Gets the maximum retained tile-plan bytes per prepared page.</summary>
    public long MaxPlanBytes { get; init; } = 16 * 1024 * 1024;

    /// <summary>Gets the GPU scratch sublimit; direct record tiles need no additional scratch.</summary>
    public long MaxScratchBytes { get; init; } = 32 * 1024 * 1024;

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(TileSizePixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxPlanBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxScratchBytes);
    }
}
