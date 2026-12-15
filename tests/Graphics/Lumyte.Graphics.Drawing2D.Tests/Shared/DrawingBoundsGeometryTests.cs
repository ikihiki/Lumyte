using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks transformed bounds against the former corner enumeration.</summary>
public sealed partial class DrawingBoundsGeometryTests
{
    private static (Vector2 Minimum, Vector2 Maximum) Reference(Vector2 first, Vector2 last, Matrix3x2 transform)
    {
        Vector2[] corners = [first, new(last.X, first.Y), new(first.X, last.Y), last];
        Vector2 minimum = new(float.PositiveInfinity);
        Vector2 maximum = new(float.NegativeInfinity);
        foreach (Vector2 point in corners.Select(point => Vector2.Transform(point, transform)))
        {
            minimum = Vector2.Min(minimum, point);
            maximum = Vector2.Max(maximum, point);
        }

        return (minimum, maximum);
    }

    private static ScissorRect ReferenceScissor(Rect2D rect, Matrix3x2 transform, DrawingTargetInfo2D target)
    {
        (Vector2 minimum, Vector2 maximum) = Reference(new(rect.X, rect.Y), new(rect.X + rect.Width, rect.Y + rect.Height), transform);
        Vector2 extent = maximum - minimum;
        Vector2 upper = minimum + extent + Vector2.One;
        minimum -= Vector2.One;
        uint x = (uint)Math.Clamp(MathF.Floor(minimum.X), 0, target.Description.Width);
        uint y = (uint)Math.Clamp(MathF.Floor(minimum.Y), 0, target.Description.Height);
        uint right = (uint)Math.Clamp(MathF.Ceiling(upper.X), x, target.Description.Width);
        uint bottom = (uint)Math.Clamp(MathF.Ceiling(upper.Y), y, target.Description.Height);
        return new(x, y, right - x, bottom - y);
    }

    private static DrawingTargetInfo2D Target() => new() { Description = new() { Width = 256, Height = 256, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment } };
}
