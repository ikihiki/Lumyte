using Lumyte.Virtualization;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>A bounded owner-side demand descriptor; placement is independent of rendering identity.</summary>
/// <typeparam name="TKey">The stable content key.</typeparam>
/// <param name="Key">The stable identity.</param>
/// <param name="Revision">All content and rasterization dependencies, excluding translation.</param>
/// <param name="Destination">Frame-local image placement.</param>
/// <param name="Clip">Frame-local clipping bounds.</param>
/// <param name="Visible">Whether eviction must protect this entry.</param>
public sealed record DrawingVirtualRequest2D<TKey>(TKey Key, long Revision, Rect2D Destination, Rect2D Clip, bool Visible = true)
    where TKey : notnull
{
    /// <summary>Gets the double-precision content-space bounds used by CPU preparation queries.</summary>
    public VirtualBounds ContentBounds { get; init; }
}
