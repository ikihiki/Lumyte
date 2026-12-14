using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>A borrowed premultiplied image and its placement in device pixels.</summary>
/// <param name="Image">A single-level texture in sampled state through GPU completion.</param>
/// <param name="Destination">The rectangle occupied by the full image in the target.</param>
/// <param name="Clip">The axis-aligned clipping rectangle in the target.</param>
public readonly record struct DrawingImagePlacement2D(IGraphicsTexture Image, Rect2D Destination, Rect2D Clip);
