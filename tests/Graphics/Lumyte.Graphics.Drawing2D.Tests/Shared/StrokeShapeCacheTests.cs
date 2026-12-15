namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks independent shape retention across placement and content changes.</summary>
public sealed partial class StrokeShapeCacheTests
{
    private static Path2D Line(float x)
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(new(x, 10));
        builder.LineTo(new(x + 20, 20));
        return builder.Build();
    }
}
