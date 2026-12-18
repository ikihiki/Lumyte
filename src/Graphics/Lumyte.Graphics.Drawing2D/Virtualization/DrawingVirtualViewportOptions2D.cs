using Lumyte.Virtualization;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Bounds CPU preparation and all image ownership for a virtual drawing viewport.</summary>
public sealed record DrawingVirtualViewportOptions2D
{
    /// <summary>Gets CPU content, reservation and concurrent preparation limits.</summary>
    public VirtualCacheOptions Commands { get; init; } = new();

    /// <summary>Gets the combined image charge limit including active work and frame pins.</summary>
    public long MaxImageBytes { get; init; } = 256L * 1024 * 1024;

    /// <summary>Gets an optional shared ledger across fallback generations and presentation frames.</summary>
    public DrawingImageBudget2D? ImageBudget { get; init; }

    /// <summary>Gets this generation's retained image cap, excluding other generations and producer reservations.</summary>
    public long MaxCachedImageBytes { get; init; } = long.MaxValue;

    /// <summary>Gets the bounded cache and demand descriptor count.</summary>
    public int MaxEntries { get; init; } = 256;
}
