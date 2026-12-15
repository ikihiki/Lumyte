using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Strict explicit line-progress scope and bounded immutable gradient preparation outside recording.</summary>
public sealed class LineProgressPreparationTests
{
    /// <summary>Only explicit pure-gradient compilation enables progress, never ordinary/camera/feature evaluation.</summary>
    [Fact]
    public void ExplicitProgressContext()
    {
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.Parse("[\"line-progress\"]"));
        var expression = MapStyleExpression.ParseLineGradient("[\"line-progress\"]");
        Assert.False(expression.IsFeatureConstant);
        Assert.True(expression.IsLineProgressOnly);
        Assert.Equal(0.25, expression.EvaluateLineProgress(0.25));
        Assert.Throws<InvalidOperationException>(() => expression.Evaluate(new(null, MapGeometryType.LineString, [], []), 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => expression.EvaluateLineProgress(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => expression.EvaluateLineProgress(1.1));
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.ParseLineGradient("[\"zoom\"]"));
        Assert.Throws<NotSupportedException>(() => MapStyleExpression.ParseLineGradient("[\"get\",\"color\"]"));
    }

    /// <summary>Literal/match labels are data, not active progress/camera operators.</summary>
    [Fact]
    public void LiteralScopeAndLabels()
    {
        var literal = MapStyleExpression.Parse("[\"literal\",[\"line-progress\"]]");
        Assert.IsAssignableFrom<IReadOnlyList<object?>>(literal.Evaluate(new(null, MapGeometryType.LineString, [], []), 0));
        var labels = MapStyleExpression.ParseLineGradient("[\"match\",\"zoom\",[\"zoom\",\"line-progress\"],\"red\",\"blue\"]");
        Assert.Equal("red", labels.EvaluateLineProgress(0.5));
    }

    /// <summary>Prepared color samples and independent opacity preserve original nonuniform/clipped source fractions.</summary>
    [Fact]
    public void PreparedSourceGradientPaint()
    {
        var gradient = new MapLineGradient(MapStyleExpression.ParseLineGradient("[\"interpolate\",[\"linear\"],[\"line-progress\"],0,\"red\",1,\"blue\"]"));
        Assert.Equal(65, gradient.Stops.Count);
        Assert.Equal(0.5f, gradient.Stops[32].Color.R, 5);
        var metrics = new MapLineMetrics([0.2, 0.7, 0.8], 1);
        PaintGraph2D paint = gradient.CreatePaint([new(0, 0), new(100, 0), new(100, 100)], metrics, 0.5f);
        OpacityPaintNode2D opacity = Assert.IsType<OpacityPaintNode2D>(paint.Root);
        Assert.Equal(0.5f, opacity.Opacity);
        Assert.Equal(metrics.Progress, Assert.IsType<PolylinePaintNode2D>(opacity.Child).SourceProgress);
        Assert.Throws<ArgumentException>(() => gradient.CreatePaint([Vector2.Zero, Vector2.One], metrics));
        Assert.Throws<ArgumentOutOfRangeException>(() => gradient.CreatePaint([Vector2.Zero, Vector2.One], new([0, 1], 1), -1));
        Assert.Throws<NotSupportedException>(() => new MapLineGradient(MapStyleExpression.Parse("[\"zoom\"]")));
        Assert.Throws<InvalidOperationException>(() => new MapLineGradient(MapStyleExpression.ParseLineGradient("1")));
    }

    /// <summary>The fixed sample grid shares cumulative operation/string budgets and observes cancellation.</summary>
    [Fact]
    public void AggregatePreparationBudgetsAndStop()
    {
        var bindings = new List<string> { "\"x0\",1" };
        for (int index = 1; index <= 10; index++)
        {
            bindings.Add("\"x" + index + "\",[\"+\",[\"var\",\"x" + (index - 1) + "\"],[\"var\",\"x" + (index - 1) + "\"]]");
        }

        var work = MapStyleExpression.ParseLineGradient("[\"let\"," + string.Join(",", bindings) + ",[\"case\",[\">\",[\"var\",\"x10\"],0],\"red\",\"blue\"]]");
        Assert.Equal("red", work.EvaluateLineProgress(0.5));
        Assert.Throws<InvalidOperationException>(() => new MapLineGradient(work));
        string text = new('x', 3000);
        var strings = MapStyleExpression.ParseLineGradient("[\"case\",[\"==\",[\"concat\",\"" + text + "\"],\"" + text + "\"],\"red\",\"blue\"]");
        Assert.Equal("red", strings.EvaluateLineProgress(0.5));
        Assert.Throws<InvalidOperationException>(() => new MapLineGradient(strings));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => new MapLineGradient(MapStyleExpression.ParseLineGradient("\"red\""), stop.Token));
    }
}
