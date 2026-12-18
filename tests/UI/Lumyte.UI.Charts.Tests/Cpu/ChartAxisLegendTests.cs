using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Mathematics.Colors;
using Lumyte.Tests;
using Lumyte.UI.Media;
using Xunit;
using static Lumyte.UI.Charts.Compose;

namespace Lumyte.UI.Charts.Tests;

/// <summary>Checks readable ticks, measured margins, collision suppression and legends.</summary>
public sealed class ChartAxisLegendTests
{
    /// <summary>Automatic ticks use stable readable decimal steps inside the visible range.</summary>
    [Fact]
    public void NiceTicksUseReadableSteps()
    {
        Assert.Equal(new double[] { 0, 20, 40, 60, 80 }, ChartTicks.Create(0, 83, 5));
        Assert.Equal(new double[] { -10, 0, 10 }, ChartTicks.Create(-13, 14));
        Assert.Equal(new double[] { 0, 5, 10 }, ChartTicks.Create(0, 10, 2));
    }

    /// <summary>Extreme ranges must terminate with finite strictly ascending ticks.</summary>
    /// <param name="minimum">The lower bound.</param>
    /// <param name="maximum">The upper bound.</param>
    [Theory]
    [InlineData(0, double.Epsilon)]
    [InlineData(-double.Epsilon, double.Epsilon)]
    [InlineData(1e20, 1.000000000000001e20)]
    [InlineData(-1e300, -0.9e300)]
    [InlineData(-1e307, 1e307)]
    public void ExtremeTicksRemainFiniteAndBounded(double minimum, double maximum)
    {
        IReadOnlyList<double> ticks = ChartTicks.Create(minimum, maximum);
        Assert.InRange(ticks.Count, 2, 128);
        for (int i = 0; i < ticks.Count; i++)
        {
            Assert.True(double.IsFinite(ticks[i]));
            Assert.InRange(ticks[i], minimum, maximum);
            if (i > 0)
            {
                Assert.True(ticks[i] > ticks[i - 1]);
            }
        }
    }

    /// <summary>Invalid tick ranges and interval counts are rejected.</summary>
    [Fact]
    public void InvalidTicksFailClosed()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ChartTicks.Create(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChartTicks.Create(double.NaN, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChartTicks.Create(0, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ChartTicks.Create(0, 1, 21));
    }

    /// <summary>Long labels enlarge the Y gutter without changing shared plot coordinates.</summary>
    [Fact]
    public void LabelMeasurementsDetermineMargins()
    {
        var labels = new Labels(80, 14);
        using var surface = new UiSurface(ChartScale(viewport: new ChartViewport(0, 10, 0, 10), axes: new ChartAxes(labels))[
            LinePlot(), ScatterPlot()]);
        Record(surface, 320, 180);
        Assert.Equal(new Rect2D(88, 7, 192, 151), surface.RootElement.Children[0].Bounds);
        Assert.Equal(surface.RootElement.Children[0].Bounds, surface.RootElement.Children[1].Bounds);
    }

    /// <summary>Dense labels are hidden instead of overlapping, while ticks remain present.</summary>
    [Fact]
    public void NarrowAxesSuppressOverlappingLabels()
    {
        using var surface = new UiSurface(ChartScale(viewport: new ChartViewport(0, 10, 0, 10), axes: new ChartAxes(new Labels(60, 10), intervals: 20, automaticTicks: false)));
        DrawList2D drawing = Record(surface, 200, 100);
        Assert.Equal(44, drawing.ObservedCommands().OfType<DrawLineCommand2D>().Count());
        FillRectCommand2D[] labels = drawing.ObservedCommands().OfType<FillRectCommand2D>().ToArray();
        Assert.InRange(labels.Length, 1, 15);
        Rect2D[] boxes = labels.Select(label => new Rect2D(label.State.Transform.M31, label.State.Transform.M32, 60, 10)).ToArray();
        for (int a = 0; a < boxes.Length; a++)
        {
            for (int b = a + 1; b < boxes.Length; b++)
            {
                Rect2D one = boxes[a], two = boxes[b];
                Assert.True(one.X + one.Width <= two.X || two.X + two.Width <= one.X || one.Y + one.Height <= two.Y || two.Y + two.Height <= one.Y);
            }
        }
    }

    /// <summary>Tiny bodies remain finite with no drawable plot area.</summary>
    [Fact]
    public void TinyAxisBodiesRemainFinite()
    {
        using var surface = new UiSurface(ChartScale(viewport: new ChartViewport(0, 1, 0, 1), axes: new ChartAxes(new Labels(80, 10)))[ScatterPlot()]);
        Assert.Equal(0, Record(surface, 10, 5).Count);
        Assert.Equal(0, surface.RootElement.Children[0].Size.X);
        Assert.Equal(0, surface.RootElement.Children[0].Size.Y);
    }

    /// <summary>Standalone legends wrap and keep line, point and label ordering.</summary>
    [Fact]
    public void LegendsWrapAndRecordSymbols()
    {
        var labels = new Labels(60, 10);
        using var surface = new UiSurface(Lumyte.UI.CoreCompose.Panel()[ChartLegend(series: Series(), labels: labels)]);
        DrawList2D drawing = Record(surface, 100, 100, tight: false);
        Assert.Equal(new Vector2(86, 44), Assert.Single(surface.RootElement.Children).Size);
        Assert.Equal(3, drawing.ObservedCommands().OfType<DrawLineCommand2D>().Count());
        Assert.Equal(3, drawing.ObservedCommands().OfType<FillCircleCommand2D>().Count());
        Assert.Equal(3, drawing.ObservedCommands().OfType<FillRectCommand2D>().Count());
        Assert.Equal(new[] { "CPU", "Memory", "Disk" }, labels.Values);
    }

    /// <summary>Normal charts reserve legend space and choose their own symbol kind.</summary>
    /// <param name="scatter">Whether a scatter chart is used.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConcreteChartsIntegrateLegends(bool scatter)
    {
        var legend = new ChartLegendOptions(new Labels(60, 10));
        using var surface = new UiSurface(scatter
            ? ScatterChart(viewport: new ChartViewport(0, 1, 0, 1), series: Series(), legend: legend)
            : LineChart(viewport: new ChartViewport(0, 1, 0, 1), series: Series(), legend: legend));
        DrawList2D drawing = Record(surface, 100, 100);
        UiElement flex = Assert.Single(surface.RootElement.Children);
        Assert.Equal(2, flex.Children.Count);
        UiElement scale = flex.Children[0], key = flex.Children[1];
        Assert.Equal(56, scale.Size.Y);
        Assert.Equal(56, key.Bounds.Y);
        Assert.Equal(44, key.Size.Y);
        Assert.Equal(scatter ? 0 : 3, drawing.ObservedCommands().OfType<DrawLineCommand2D>().Count());
        Assert.Equal(scatter ? 3 : 0, drawing.ObservedCommands().OfType<FillCircleCommand2D>().Count());
        using UiDrawingScene2D scene = surface.CreateDrawingScene();
        scene.Update();
        scene.Update();
        Assert.Equal(0, scene.LastRecordingCount);
    }

    /// <summary>Empty legends and missing text providers have explicit behavior.</summary>
    [Fact]
    public void EmptyLegendAndMissingProvider()
    {
        using var empty = new UiSurface(Lumyte.UI.CoreCompose.Panel()[ChartLegend(labels: new Labels(20, 10))]);
        Assert.Equal(0, Record(empty, 100, 100, tight: false).Count);
        Assert.Equal(Vector2.Zero, Assert.Single(empty.RootElement.Children).Size);
        Assert.Throws<ArgumentNullException>(() => new UiSurface(ChartLegend()));
        Assert.Throws<ArgumentNullException>(() => new ChartLegendOptions(null!));
    }

    private static ChartSeries[] Series() => [
        new("cpu", "CPU", Array.Empty<ChartPoint>(), SRgba<float>.Blue),
        new("memory", "Memory", Array.Empty<ChartPoint>(), SRgba<float>.Green),
        new("disk", "Disk", Array.Empty<ChartPoint>(), SRgba<float>.Red)];

    private static DrawList2D Record(UiSurface surface, float width, float height, bool tight = true)
    {
        if (tight)
        {
            surface.Root.Width = width;
            surface.Root.Height = height;
        }

        surface.SetViewport(new(width, height));
        surface.UpdateLayout();
        var canvas = new Fake2D();
        canvas.Begin();
        surface.Record(canvas);
        return canvas.End();
    }

    private sealed class Labels(float width, float height) : ITextLayoutProvider
    {
        internal List<string> Values { get; } = [];

        public TextLayout2D CreateLayout(string value, float maximumWidth, Lumyte.UI.Styling.TextStyle? style = null)
        {
            Values.Add(value);
            float measured = Math.Min(width, maximumWidth);
            var bounds = new Rect2D(0, 0, measured, height);
            return TextLayout2D.FromDrawings(value, bounds, bounds, 1, new TextDrawing2D[] { new TextPaintGeometry2D(PaintGraph2D.Solid(SRgba<float>.Black), bounds) });
        }
    }
}
