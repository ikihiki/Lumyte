using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

/// <summary>Immutable nearest-line image coordinates: X is cumulative logical distance, Y is signed lateral distance.</summary>
/// <param name="Points">Copied bounded polyline vertices; nearest-edge ties prefer the earliest edge.</param>
/// <param name="Pattern">Borrowed image descriptor mapping source-relative texels into line-distance coordinates.</param>
public sealed record PolylineImagePaintNode2D(IReadOnlyList<Vector2> Points, ImagePattern2D Pattern) : PaintNode2D;
