namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks the dependencies and bounded lifetime of reusable local geometry.</summary>
public sealed partial class PathGeometryCacheTests
{
    private static Path2D Path(PathOptimizationHints2D hints)
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(new(10, 20));
        builder.LineTo(new(70, 20));
        return builder.Build(hints);
    }
}
