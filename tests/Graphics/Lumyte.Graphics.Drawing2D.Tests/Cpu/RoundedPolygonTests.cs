using System.Numerics;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Bounded closed-contour rounding without native resources or partial builder mutation.</summary>
public sealed class RoundedPolygonTests
{
    /// <summary>Trimming is edge-bounded and stable under duplicate/closing vertex normalization.</summary>
    /// <param name="distance">Logical edge trim.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(100)]
    public void BoundedCornerGeometry(float distance)
    {
        var builder = new PathBuilder2D();
        builder.AddRoundedPolygon([new(0, 0), new(10, 0), new(10, 10), new(0, 10)], distance);
        Path2D path = builder.Build();
        Assert.Equal(9, path.Segments.Count);
        Assert.Equal(PathVerb2D.Close, path.Segments[^1].Verb);
        Assert.Equal(Math.Min(distance, 5), path.Segments[0].P0.Y);
        Assert.Equal(0, path.Segments[0].P0.X);
        var normalized = new PathBuilder2D();
        normalized.AddRoundedPolygon([new(0, 0), new(0, 0), new(10, 0), new(10, 10), new(0, 10), new(0, 0)], distance);
        Assert.Equal(path.Segments, normalized.Build().Segments);
        Assert.Equal(distance == 0 ? 0 : 4, path.Segments.Count(segment => segment.Verb == PathVerb2D.Quadratic));
    }

    /// <summary>Malformed points, input caps and cancellation leave prior geometry untouched.</summary>
    [Fact]
    public void AtomicFailureAndOwnership()
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(new(5, 5));
        builder.LineTo(new(6, 6));
        Path2D original = builder.Build();
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddRoundedPolygon([new(0, 0), new(float.NaN, 0), new(1, 1)], 1));
        Assert.Throws<ArgumentException>(() => builder.AddRoundedPolygon([new(0, 0), new(0, 0), new(1, 1)], 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddRoundedPolygon([new(0, 0), new(1, 0), new(1, 1)], -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.AddRoundedPolygon([new(0, 0), new(1, 0), new(1, 1), new(0, 1)], 1, 3));
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        Assert.Throws<OperationCanceledException>(() => builder.AddRoundedPolygon([new(0, 0), new(1, 0), new(1, 1)], 1, cancellationToken: stopped.Token));
        Assert.Equal(original.Segments, builder.Build().Segments);
        Vector2[] points = [new(0, 0), new(10, 0), new(10, 10)];
        builder.AddRoundedPolygon(points, 2);
        Path2D result = builder.Build();
        Array.Fill(points, new(999, 999));
        Assert.DoesNotContain(result.Segments, segment => segment.P0 == new Vector2(999, 999));
    }
}
