namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks that partial retirement preserves edge and row address relationships.</summary>
public sealed partial class ScanlineCacheRetirementTests
{
    private static Path2D Box(float x)
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(new(x, 0));
        builder.LineTo(new(x + 10, 0));
        builder.LineTo(new(x + 10, 10));
        builder.LineTo(new(x, 10));
        builder.Close();
        return builder.Build();
    }
}
