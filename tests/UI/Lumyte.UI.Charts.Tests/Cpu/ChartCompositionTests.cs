using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.Tests;
using Lumyte.UI.Media;
using Xunit;
using static Lumyte.UI.Charts.Compose;

namespace Lumyte.UI.Charts.Tests;

/// <summary>Checks public scale composition and concrete chart ownership.</summary>
public sealed class ChartCompositionTests
{
    private static readonly ChartViewport _bounds = new(0, 10, 0, 10);

    /// <summary>Indexer children occupy the same area and record back to front.</summary>
    /// <param name="reverse">Whether markers are behind lines.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IndexerOverlaysInDeclarationOrder(bool reverse)
    {
        ChartSeries[] series = [Series(new(0, 0), new(10, 10))];
        Definitions.LinePlot line = LinePlot(series: series);
        Definitions.ScatterPlot scatter = ScatterPlot(series: series, markerSize: 8);
        using var surface = new UiSurface(reverse
            ? ChartScale(viewport: _bounds)[scatter, line]
            : ChartScale(viewport: _bounds)[line, scatter]);
        DrawList2D drawing = Record(surface);
        Assert.Equal(3, drawing.Count);
        Assert.IsType<FillCircleCommand2D>(drawing.ObservedCommands()[reverse ? 0 : 1]);
        Assert.IsType<DrawLineCommand2D>(drawing.ObservedCommands()[reverse ? 2 : 0]);
        Assert.Equal(surface.RootElement.Children[0].Bounds, surface.RootElement.Children[1].Bounds);
    }

    /// <summary>A range update changes both plots without replacing their identities.</summary>
    [Fact]
    public void SharedRangeUpdatesEveryChild()
    {
        var range = Signal.Create(_bounds);
        ChartSeries[] series = [Series(new(0, 0), new(5, 5))];
        using var surface = new UiSurface(ChartScale(viewport: range)[LinePlot(series: series), ScatterPlot(series: series)]);
        Record(surface);
        UiElement[] children = surface.RootElement.Children.ToArray();
        range.Value = new(0, 20, 0, 20);
        DrawList2D drawing = Record(surface);
        Assert.Equal(children, surface.RootElement.Children);
        Assert.Equal(new Vector2(50, 75), Assert.IsType<DrawLineCommand2D>(drawing.ObservedCommands()[0]).End);
        Assert.Equal(new Vector2(50, 75), Assert.IsType<FillCircleCommand2D>(drawing.ObservedCommands()[2]).Center);
    }

    /// <summary>Concrete charts own independent ranges and compose the appropriate plot.</summary>
    [Fact]
    public void ConcreteChartsComposeAndOwnState()
    {
        using var line = new UiSurface(LineChart(viewport: _bounds, series: new[] { Series(new(0, 0), new(10, 10)) }));
        using var scatter = new UiSurface(ScatterChart(viewport: new ChartViewport(0, 20, 0, 20), series: new[] { Series(new ChartPoint(5, 5)) }));
        Record(line);
        Record(scatter);
        Assert.Equal(_bounds, Assert.IsType<LineChartElement>(line.RootElement).Viewport);
        Assert.NotEqual(_bounds, Assert.IsType<ScatterChartElement>(scatter.RootElement).Viewport);
        Assert.IsType<LinePlotElement>(Assert.Single(Assert.Single(line.RootElement.Children).Children));
        Assert.IsType<ScatterPlotElement>(Assert.Single(Assert.Single(scatter.RootElement.Children).Children));
    }

    /// <summary>Markers include isolated observations, skip missing values, and preserve edge overlap.</summary>
    [Fact]
    public void ScatterUsesFixedSizeAndClipsEdges()
    {
        ChartSeries[] series = [Series(new(0, 0), new(5, null), new(10.1, 5), new(11, 5))];
        using var surface = new UiSurface(ScatterChart(viewport: _bounds, series: series, markerSize: 8));
        DrawList2D drawing = Record(surface);
        Assert.Equal(2, drawing.Count);
        foreach (FillCircleCommand2D marker in drawing.ObservedCommands().Cast<FillCircleCommand2D>())
        {
            Assert.Equal(4, marker.Radius);
        }
    }

    /// <summary>Plot declarations cannot silently invent a coordinate system.</summary>
    [Fact]
    public void PlotsRequireScale()
    {
        Assert.Throws<ArgumentException>(() => new UiSurface(LinePlot()));
        Assert.Throws<ArgumentException>(() => new UiSurface(ScatterPlot()));
        Assert.Throws<ArgumentException>(() => new UiSurface(ChartScale(viewport: _bounds)[Lumyte.UI.CoreCompose.Panel()]));
    }

    /// <summary>Invalid marker dimensions fail during preparation.</summary>
    /// <param name="size">The invalid logical diameter.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void RejectsInvalidMarkers(float size) => Assert.Throws<ArgumentOutOfRangeException>(() => new UiSurface(ScatterChart(viewport: _bounds, markerSize: size)));

    /// <summary>Retained scatter content is reused when nothing changes.</summary>
    [Fact]
    public void ScatterRetainedSceneStabilizes()
    {
        using var surface = new UiSurface(ScatterChart(viewport: _bounds, series: new[] { Series(new ChartPoint(5, 5)) }));
        surface.SetViewport(new(200, 100));
        using UiDrawingScene2D scene = surface.CreateDrawingScene();
        scene.Update();
        scene.Update();
        Assert.Equal(0, scene.LastRecordingCount);
    }

    /// <summary>Outer ticks and labels use the same linear range as the inset plot.</summary>
    [Fact]
    public void AxesReserveSpaceAndFormatValues()
    {
        var labels = new LabelProvider();
        var axes = new ChartAxes(labels, intervals: 2, formatX: x => "X=" + x, formatY: y => "Y=" + y);
        using var surface = new UiSurface(LineChart(viewport: _bounds, axes: axes, series: new[] { Series(new(0, 0), new(10, 10)) }));
        DrawList2D drawing = Record(surface);
        Assert.Equal(new[] { "X=0", "X=5", "X=10", "Y=0", "Y=5", "Y=10" }, labels.Values);
        UiElement plot = Assert.Single(Assert.Single(surface.RootElement.Children).Children);
        Assert.Equal(new Rect2D(28, 5, 162, 77), plot.Bounds);
        Assert.Equal(9, drawing.Count);
    }

    /// <summary>Axes remain optional for compatibility and invalid tick settings fail immediately.</summary>
    [Fact]
    public void RejectsInvalidAxisSettings()
    {
        Assert.Throws<ArgumentNullException>(() => new ChartAxes(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartAxes(new LabelProvider(), intervals: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartAxes(new LabelProvider(), intervals: 21));
    }

    /// <summary>Unsupported line projection fails before an advanced scale replaces the live tree.</summary>
    [Fact]
    public void InvalidScaleRebuildKeepsPublishedContent()
    {
        using var surface = new UiSurface(ChartScale(viewport: _bounds)[LinePlot(series: new[] { Series(new(0, 0), new(5, 5)) })]);
        Record(surface);
        UiElement before = surface.RootElement;
        var invalid = new ChartSeries("invalid", "Invalid", new ChartPoint[] { new(-double.MaxValue, 0), new(double.MaxValue, 1) }, SRgba<float>.Blue);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
        {
            surface.Rebuild(ChartScale(viewport: new ChartViewport(0, 1, 0, 1))[LinePlot(series: new[] { invalid })]);
            surface.UpdateTree();
        });
        Assert.Same(before, surface.RootElement);
        surface.Rebuild(ChartScale(viewport: _bounds)[LinePlot(series: new[] { Series(new(0, 0), new(5, 5)) })]);
        Assert.Single(Record(surface).ObservedCommands());
        Assert.Same(before, surface.RootElement);
    }

    /// <summary>Range changes reproject retained scatter data and keep the marker diameter fixed.</summary>
    [Fact]
    public void ScatterRangeChangesPreserveIdentityAndSize()
    {
        var range = Signal.Create(_bounds);
        using var surface = new UiSurface(ScatterChart(viewport: range, series: new[] { Series(new ChartPoint(5, 5)) }, markerSize: 8));
        Record(surface);
        UiElement root = surface.RootElement;
        range.Value = new(0, 20, 0, 20);
        FillCircleCommand2D marker = Assert.IsType<FillCircleCommand2D>(Assert.Single(Record(surface).ObservedCommands()));
        Assert.Same(root, surface.RootElement);
        Assert.Equal(new Vector2(50, 75), marker.Center);
        Assert.Equal(4, marker.Radius);
    }

    private static ChartSeries Series(params ChartPoint[] points) => new("data", "Data", points, SRgba<float>.Blue);

    private static DrawList2D Record(UiSurface surface)
    {
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        var canvas = new Fake2D();
        canvas.Begin();
        surface.Record(canvas);
        return canvas.End();
    }

    private sealed class LabelProvider : ITextLayoutProvider
    {
        internal List<string> Values { get; } = [];

        public TextLayout2D CreateLayout(string value, float maximumWidth, Lumyte.UI.Styling.TextStyle? style = null)
        {
            Values.Add(value);
            return TextLayout2D.FromDrawings(value, new(0, 0, 20, 10), new(0, 0, 20, 10), 1, Array.Empty<TextDrawing2D>());
        }
    }
}
