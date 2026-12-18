using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.Tests;
using Xunit;

namespace Lumyte.Graphics.Svg.Tests;

/// <summary>Ensures the CPU spy detects drawing mutations rather than merely counting commands.</summary>
public sealed class Fake2DTests
{
    /// <summary>Changes to paint, geometry, placement, clip or painter order change the captured contract.</summary>
    /// <param name="mutation">The single drawing mutation.</param>
    [Theory]
    [InlineData("paint")]
    [InlineData("geometry")]
    [InlineData("placement")]
    [InlineData("clip")]
    [InlineData("order")]
    public void DrawingMutationsAreDetected(string mutation)
    {
        string[] expected = Record(null);
        Assert.NotEqual(expected, Record(mutation));
        Assert.Equal(expected, Record(null));

        static string[] Record(string? change)
        {
            var canvas = new Fake2D();
            canvas.Begin();
            canvas.Translate(change == "placement" ? new(3, 0) : new(2, 0));
            canvas.ClipRect(new(0, 0, change == "clip" ? 8 : 10, 10));
            var red = new SRgba<float>(1, 0, 0, 1);
            var blue = new SRgba<float>(0, 0, 1, 1);
            if (change == "order")
            {
                canvas.FillCircle(new(4, 4), 2, blue);
            }

            canvas.FillRect(new(0, 0, change == "geometry" ? 7 : 6, 6), change == "paint" ? blue : red);
            if (change != "order")
            {
                canvas.FillCircle(new(4, 4), 2, blue);
            }

            return canvas.End().Commands.Select(Fake2D.Describe).ToArray();
        }
    }

    /// <summary>Equivalent rectangular intersections compare equally, but arbitrary paths cannot silently use their bounds.</summary>
    [Fact]
    public void ComplexClipsAreRejectedInsteadOfApproximated()
    {
        var path = new PathBuilder2D();
        path.MoveTo(new(0, 0));
        path.LineTo(new(10, 0));
        path.LineTo(new(5, 10));
        path.Close();
        var canvas = new Fake2D();
        canvas.Begin();
        canvas.ClipPath(path.Build());
        canvas.FillRect(new(0, 0, 10, 10), new SRgba<float>(1, 0, 0, 1));
        DrawingCommand2D command = Assert.Single(canvas.End().Commands);
        Assert.Throws<NotSupportedException>(() => Fake2D.Describe(command, true));
    }
}
