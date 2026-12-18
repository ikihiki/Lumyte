namespace Lumyte.Graphics.Drawing2D;

/// <summary>A completed cache image and its frame-local placement, independent of cache identity.</summary>
/// <param name="Image">The cache-owned image to pin before publication.</param>
/// <param name="Destination">The device-pixel placement.</param>
/// <param name="Clip">The device-pixel clip.</param>
public readonly record struct DrawingVirtualImagePlacement2D(DrawingVirtualImage2D Image, Rect2D Destination, Rect2D Clip);
