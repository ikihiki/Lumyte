namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Restricts rectangle specialization to exactly representable canonical contours.</summary>
public sealed partial class RectanglePathTests
{
    private static Path2D Rectangle(float left, float top, float right, float bottom)
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(new(left, top));
        builder.LineTo(new(right, top));
        builder.LineTo(new(right, bottom));
        builder.LineTo(new(left, bottom));
        builder.Close();
        return builder.Build();
    }
}
