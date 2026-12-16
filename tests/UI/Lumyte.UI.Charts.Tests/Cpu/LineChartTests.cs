using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Signals;
using Xunit;
using static Lumyte.UI.Charts.Compose;

namespace Lumyte.UI.Charts.Tests;

/// <summary>Checks immutable data, clipping and retained UI updates without a GPU.</summary>
public sealed class LineChartTests
{
    private static readonly ChartViewport _bounds = new(0, 10, 0, 10);

    /// <summary>Copies caller data and preserves missing observations.</summary>
    [Fact]
    public void SeriesCopiesInput()
    {
        ChartPoint[] points = [new(0, 1), new(1, null)];
        ChartSeries series = Make(points);
        points[0] = new(0, 9);
        Assert.Equal(1d, series.Points[0].Y);
        Assert.Null(series.Points[1].Y);
    }

    /// <summary>Rejects nonfinite coordinates and ranges on either axis.</summary>
    /// <param name="invalid">The nonfinite coordinate.</param>
    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void RejectsInvalidCoordinates(double invalid)
    {
        Assert.Throws<ArgumentException>(() => Make([new(invalid, 1)]));
        Assert.Throws<ArgumentException>(() => Make([new(1, invalid)]));
        Assert.Throws<ArgumentException>(() => Make([new(invalid, null)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartViewport(0, invalid, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartViewport(0, 1, invalid, 1));
    }

    /// <summary>Both axes require nonempty finite ranges, independently of their units.</summary>
    [Fact]
    public void RejectsInvalidRanges()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartViewport(0, 0, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartViewport(0, 1, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartViewport(1, 0, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartViewport(0, 1, 1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartViewport(-double.MaxValue, double.MaxValue, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartViewport(0, 1, -double.MaxValue, double.MaxValue));
    }

    /// <summary>Missing values split the line and never imply zero.</summary>
    [Fact]
    public void GapsBreakLines()
    {
        ChartSeries series = Make([new(0, 1), new(1, 2), new(2, null), new(3, 4)]);
        Assert.Single(LineChartGeometry.Build(series, _bounds));
        Assert.Empty(LineChartGeometry.Build(Make([]), _bounds));
        Assert.Empty(LineChartGeometry.Build(Make([new(0, 1)]), _bounds));
    }

    /// <summary>Outside samples retain their actual intersections, not clamped plateaus.</summary>
    [Fact]
    public void ClipsXAndYBounds()
    {
        ChartSeries acrossX = Make([new(-10, 5), new(20, 5)]);
        ChartSegment horizontal = Assert.Single(LineChartGeometry.Build(acrossX, _bounds));
        Assert.Equal(new Vector2(0, 0.5f), horizontal.Start);
        Assert.Equal(new Vector2(1, 0.5f), horizontal.End);
        ChartSeries acrossY = Make([new(0, -5), new(10, 15)]);
        ChartSegment diagonal = Assert.Single(LineChartGeometry.Build(acrossY, _bounds));
        Assert.Equal(new Vector2(0.25f, 1), diagonal.Start);
        Assert.Equal(new Vector2(0.75f, 0), diagonal.End);
        Assert.Empty(LineChartGeometry.Build(Make([new(0, 11), new(10, 12)]), _bounds));
    }

    /// <summary>Point order is preserved, allowing descending X, vertical edges and closed paths.</summary>
    [Fact]
    public void PreservesArbitraryXYOrder()
    {
        ChartSeries series = Make([new(10, 0), new(0, 0), new(0, 10), new(10, 0)]);
        IReadOnlyList<ChartSegment> segments = LineChartGeometry.Build(series, _bounds);
        Assert.Equal(3, segments.Count);
        Assert.Equal(new Vector2(1, 1), segments[0].Start);
        Assert.Equal(new Vector2(0, 1), segments[0].End);
        Assert.Equal(new Vector2(0, 0), segments[1].End);
        Assert.Equal(new Vector2(1, 1), segments[2].End);
        Assert.Equal(10, series.Points[0].X);
    }

    /// <summary>Negative, fractional and differently scaled axes map independently.</summary>
    [Fact]
    public void ProjectsIndependentAxes()
    {
        var viewport = new ChartViewport(-2.5, 7.5, -1000, 3000);
        ChartSegment segment = Assert.Single(LineChartGeometry.Build(Make([new(-2.5, -1000), new(2.5, 1000)]), viewport));
        Assert.Equal(new Vector2(0, 1), segment.Start);
        Assert.Equal(new Vector2(0.5f, 0.5f), segment.End);
        ChartSegment shifted = Assert.Single(LineChartGeometry.Build(Make([new(-2.5, -1000), new(2.5, 1000)]), new(-7.5, 2.5, -1000, 3000)));
        Assert.Equal(new Vector2(0.5f, 1), shifted.Start);
        Assert.Equal(new Vector2(1, 0.5f), shifted.End);
    }

    /// <summary>Read-only charts preserve identity during signal updates and record finite lines.</summary>
    [Fact]
    public void SignalsPreserveElementAndRecording()
    {
        var viewport = Signal.Create(_bounds);
        ChartSeries series = Make([new(0, 0), new(10, 10)]);
        using var surface = new UiSurface(LineChart(viewport: viewport, series: new[] { series }, width: 200, height: 100, focusable: true));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        UiElement element = surface.RootElement;
        viewport.Value = new(0, 20, 0, 20);
        surface.UpdateLayout();
        Assert.Same(element, surface.RootElement);
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        DrawList2D list = canvas.End();
        Assert.Equal(1, list.Count);
        using UiDrawingScene2D scene = surface.CreateDrawingScene();
        scene.Update();
        scene.Update();
        Assert.Equal(0, scene.LastRecordingCount);
        IReadOnlyList<UiAutomationNode> nodes = surface.CaptureAutomationSnapshot().Nodes;
        Assert.Equal(3, nodes.Count);
        foreach (UiAutomationNode node in nodes)
        {
            Assert.False(node.IsFocusable);
            Assert.Equal(UiAutomationActions.None, node.Actions);
        }
    }

    /// <summary>Duplicate series keys and unsupported geometry fail before declaration publication.</summary>
    [Fact]
    public void InvalidRebuildPreservesPublishedTree()
    {
        ChartSeries series = Make([new(0, 0), new(10, 10)]);
        using var surface = new UiSurface(LineChart(viewport: _bounds, series: new[] { series }));
        UiElement before = surface.RootElement;
        Assert.ThrowsAny<ArgumentException>(() =>
        {
            surface.Rebuild(LineChart(viewport: _bounds, series: new[] { series, series }));
            surface.UpdateTree();
        });
        Assert.Same(before, surface.RootElement);
    }

    /// <summary>Zero-size bodies produce no lines.</summary>
    [Fact]
    public void ZeroSizeDoesNotRecord()
    {
        using var surface = new UiSurface(LineChart(viewport: _bounds, series: new[] { Make([new(0, 0), new(10, 10)]) }, width: 0, height: 0));
        surface.SetViewport(new(0, 0));
        surface.UpdateLayout();
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Series-list copying and data Signal changes retain mounted identity.</summary>
    [Fact]
    public void SeriesSignalUpdatesAndCopiesList()
    {
        ChartSeries[] input = [Make([new(0, 0), new(10, 10)])];
        Compose.Definitions.LineChart declaration = LineChart(viewport: _bounds, series: input);
        input[0] = null!;
        using var first = new UiSurface(declaration);
        first.SetViewport(new(200, 100));
        first.UpdateLayout();
        var data = Signal.Create<IReadOnlyList<ChartSeries>>(declaration.Series);
        using var surface = new UiSurface(LineChart(viewport: _bounds, series: data));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        UiElement element = surface.RootElement;
        data.Value = Array.Empty<ChartSeries>();
        surface.UpdateLayout();
        Assert.Same(element, surface.RootElement);
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Arithmetic overflow is rejected during tree preparation, not recording.</summary>
    /// <param name="xAxis">Whether the overflow is horizontal.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RejectsUnsupportedProjectionBeforePublication(bool xAxis)
    {
        ChartSeries extreme = xAxis
            ? Make([new(-double.MaxValue, 0), new(double.MaxValue, 1)])
            : Make([new(0, -double.MaxValue), new(10, double.MaxValue)]);
        Assert.Throws<ArgumentOutOfRangeException>(() => new UiSurface(LineChart(viewport: new ChartViewport(0, 1, 0, 1), series: new[] { extreme })));
    }

    /// <summary>Scene viewports cull chunks and keep commands and nodes on independent X/Y pans.</summary>
    [Fact]
    public void SceneViewportCullsAndReusesChunks()
    {
        var range = Signal.Create(new ChartViewport(0, 10, 0, 10));
        ChartSeries series = Make(Enumerable.Range(0, 1025).Select(i => new ChartPoint(i, 5)).ToArray());
        using var surface = new UiSurface(LineChart(viewport: range, series: new[] { series }, width: 200, height: 100));
        surface.SetViewport(new(200, 100));
        using UiDrawingScene2D adapter = surface.CreateDrawingScene();
        adapter.Update();
        using DrawingSnapshot2D before = adapter.Scene.CaptureSnapshot();
        DrawingSceneEntry2D[] chunks = ((IDrawingSceneSource2D)before).Entries.Where(e => e.Content.Count > 0).ToArray();
        Assert.Equal(4, chunks.Length);
        Assert.Single(chunks, e => e.Visible);
        Assert.All(chunks.Where(e => e.Visible), e => Assert.NotNull(e.ViewportBounds));
        range.Value = new(600, 610, 0, 10);
        adapter.Update();
        using DrawingSnapshot2D after = adapter.Scene.CaptureSnapshot();
        DrawingSceneEntry2D[] moved = ((IDrawingSceneSource2D)after).Entries.Where(e => e.Content.Count > 0).ToArray();
        Assert.Single(moved, e => e.Visible);
        for (int i = 0; i < chunks.Length; i++)
        {
            Assert.Equal(chunks[i].Node, moved[i].Node);
            Assert.Same(chunks[i].Content, moved[i].Content);
            Assert.Equal(chunks[i].ContentRevision, moved[i].ContentRevision);
        }

        range.Value = new(600, 610, 100, 110);
        adapter.Update();
        using DrawingSnapshot2D hidden = adapter.Scene.CaptureSnapshot();
        Assert.DoesNotContain(((IDrawingSceneSource2D)hidden).Entries.Where(e => e.Content.Count > 0), e => e.Visible);
        using UiDrawingScene2D second = surface.CreateDrawingScene();
        second.Update(); // Independent adapter state must never reuse the first scene's handles.
    }

    /// <summary>Chunk boundaries preserve gaps and data removal clears scene commands.</summary>
    [Fact]
    public void SceneChunksPreserveGapsAndClearData()
    {
        ChartPoint[] points = Enumerable.Range(0, 260).Select(i => new ChartPoint(i, i == 256 ? null : 5)).ToArray();
        var data = Signal.Create<IReadOnlyList<ChartSeries>>(new[] { Make(points) });
        using var surface = new UiSurface(LineChart(viewport: new ChartViewport(0, 300, 0, 10), series: data, width: 200, height: 100));
        surface.SetViewport(new(200, 100));
        using UiDrawingScene2D adapter = surface.CreateDrawingScene();
        adapter.Update();
        using (DrawingSnapshot2D snapshot = adapter.Scene.CaptureSnapshot())
        {
            Assert.Equal(257, ((IDrawingSceneSource2D)snapshot).Entries.Sum(e => e.Content.Count));
        }

        data.Value = Array.Empty<ChartSeries>();
        adapter.Update();
        using DrawingSnapshot2D empty = adapter.Scene.CaptureSnapshot();
        Assert.All(((IDrawingSceneSource2D)empty).Entries, e => Assert.Equal(0, e.Content.Count));
    }

    /// <summary>Exact clipping preserves intersections even when floating entry and exit parameters coincide.</summary>
    /// <param name="magnitude">Finite data magnitude relative to the viewport.</param>
    [Theory]
    [InlineData(1e20)]
    [InlineData(1e40)]
    public void LargeFiniteEdgesPreserveBoundaries(double magnitude)
    {
        ChartSegment vertical = Assert.Single(LineChartGeometry.Build(Make([new(5, -magnitude), new(5, magnitude)]), _bounds));
        Assert.Equal(new Vector2(0.5f, 1), vertical.Start);
        Assert.Equal(new Vector2(0.5f, 0), vertical.End);
        ChartSegment horizontal = Assert.Single(LineChartGeometry.Build(Make([new(-magnitude, 5), new(magnitude, 5)]), _bounds));
        Assert.Equal(new Vector2(0, 0.5f), horizontal.Start);
        Assert.Equal(new Vector2(1, 0.5f), horizontal.End);
        ChartSegment diagonal = Assert.Single(LineChartGeometry.Build(Make([new(-magnitude, -magnitude), new(magnitude, magnitude)]), _bounds));
        Assert.Equal(new Vector2(0, 1), diagonal.Start);
        Assert.Equal(new Vector2(1, 0), diagonal.End);
        ChartSegment reverse = Assert.Single(LineChartGeometry.Build(Make([new(5, magnitude), new(5, -magnitude)]), _bounds));
        Assert.Equal(vertical.End, reverse.Start);
        Assert.Equal(vertical.Start, reverse.End);
        Assert.Empty(LineChartGeometry.Build(Make([new(-magnitude, 20), new(magnitude, 20)]), _bounds));
        double nearTop = Math.BitDecrement(10d);
        ChartSegment nearBoundary = Assert.Single(LineChartGeometry.Build(Make([new(0, nearTop), new(magnitude, nearTop)]), _bounds));
        Assert.Equal(new Vector2(0, (float)((10 - nearTop) / 10)), nearBoundary.Start);
    }

    /// <summary>Already accepted remote endpoints render through the scene, including subsequent pan and recovery.</summary>
    [Fact]
    public void RemoteEndpointsUseClippedSceneFallback()
    {
        var range = Signal.Create(_bounds);
        var data = Signal.Create<IReadOnlyList<ChartSeries>>(new[] { Make([new(0, 5), new(1e40, 5)]) });
        using var surface = new UiSurface(LineChart(viewport: range, series: data, width: 200, height: 100));
        surface.SetViewport(new(200, 100));
        using UiDrawingScene2D adapter = surface.CreateDrawingScene();
        foreach (ChartViewport viewport in new[] { _bounds, new ChartViewport(30, 40, 0, 10) })
        {
            range.Value = viewport;
            adapter.Update();
            using DrawingSnapshot2D snapshot = adapter.Scene.CaptureSnapshot();
            DrawingSceneEntry2D entry = Assert.Single(((IDrawingSceneSource2D)snapshot).Entries, e => e.Content.Count > 0);
            DrawLineCommand2D line = Assert.IsType<DrawLineCommand2D>(Assert.Single(entry.Content.Commands));
            Assert.True(entry.Visible);
            DrawLineCommand2D expected = RecordedLine(surface);
            Assert.Equal(expected.Start, line.Start);
            Assert.Equal(expected.End, line.End);
        }

        data.Value = new[] { Make([new(30, 0), new(40, 10)]) };
        adapter.Update();
        adapter.Update();
        Assert.Equal(0, adapter.LastRecordingCount);
    }

    /// <summary>Finite normalized geometry remains supported when pixel scale itself overflows, including resize.</summary>
    [Fact]
    public void ClippedSceneFallbackTracksSizeWhenScaleOverflows()
    {
        var range = new ChartViewport(0, double.Epsilon, 0, 1);
        ChartSeries series = Make([new(0, 0), new(double.Epsilon, 1)]);
        using var surface = new UiSurface(LineChart(viewport: range, series: new[] { series }, width: 200, height: 100));
        surface.SetViewport(new(200, 100));
        using UiDrawingScene2D adapter = surface.CreateDrawingScene();
        foreach (float width in new[] { 200f, 300f })
        {
            surface.SetViewport(new(width, 100));
            adapter.Update();
            using DrawingSnapshot2D snapshot = adapter.Scene.CaptureSnapshot();
            DrawingSceneEntry2D entry = Assert.Single(((IDrawingSceneSource2D)snapshot).Entries, e => e.Content.Count > 0);
            DrawLineCommand2D line = Assert.IsType<DrawLineCommand2D>(Assert.Single(entry.Content.Commands));
            Assert.Equal(new Vector2(width, 0), line.End);
        }
    }

    /// <summary>A large horizontal extent must not hide unsafe vertical projection precision.</summary>
    [Fact]
    public void SceneFallbackChecksAxesIndependently()
    {
        ChartSeries series = Make([new(5, -1e10), new(5, 1e10)]);
        using var surface = new UiSurface(LineChart(viewport: _bounds, series: new[] { series }));
        surface.SetViewport(new(1_000_000, 100));
        using UiDrawingScene2D adapter = surface.CreateDrawingScene();
        adapter.Update();
        using DrawingSnapshot2D snapshot = adapter.Scene.CaptureSnapshot();
        DrawingSceneEntry2D entry = Assert.Single(((IDrawingSceneSource2D)snapshot).Entries, e => e.Content.Count > 0);
        DrawLineCommand2D line = Assert.IsType<DrawLineCommand2D>(Assert.Single(entry.Content.Commands));
        Assert.Equal(new Vector2(500_000, 100.5f), line.Start);
        Assert.Equal(new Vector2(500_000, -0.5f), line.End);
    }

    /// <summary>Finite but coarse float coordinates must not truncate the visible endpoint.</summary>
    /// <param name="reverse">Whether the input traverses the line in reverse.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SceneFallbackPreservesFloatPrecision(bool reverse)
    {
        ChartPoint[] points = reverse ? [new(10, 5), new(-1e7, 5)] : [new(-1e7, 5), new(10, 5)];
        ChartSeries series = Make(points);
        var range = Signal.Create(_bounds);
        using var surface = new UiSurface(LineChart(viewport: range, series: new[] { series }, width: 200, height: 100));
        surface.SetViewport(new(200, 100));
        using UiDrawingScene2D adapter = surface.CreateDrawingScene();
        foreach (ChartViewport viewport in new[] { _bounds, new ChartViewport(0.005, 10.005, 0, 10) })
        {
            range.Value = viewport;
            adapter.Update();
            using DrawingSnapshot2D snapshot = adapter.Scene.CaptureSnapshot();
            DrawingSceneEntry2D entry = Assert.Single(((IDrawingSceneSource2D)snapshot).Entries, e => e.Content.Count > 0);
            DrawLineCommand2D line = Assert.IsType<DrawLineCommand2D>(Assert.Single(entry.Content.Commands));
            DrawLineCommand2D expected = RecordedLine(surface);
            Assert.Equal(expected.Start, line.Start);
            Assert.Equal(expected.End, line.End);
            if (viewport.MinimumX == 0)
            {
                Assert.Equal(new Vector2(200, 50), reverse ? line.Start : line.End);
            }
        }
    }

    /// <summary>Centerlines just outside the range retain their overlapping stroke in every recording path.</summary>
    /// <param name="fallback">Whether an extreme endpoint forces the clipped fallback.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StrokeOverlapMatchesOrdinaryRecording(bool fallback)
    {
        ChartSeries series = Make([new(0, 10.1), new(fallback ? 1e40 : 10, 10.1)]);
        Assert.Empty(LineChartGeometry.Build(series, _bounds)); // The public data-geometry API clips centerlines.
        using var surface = new UiSurface(LineChart(viewport: _bounds, series: new[] { series }, width: 200, height: 100, strokeWidth: 4));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        DrawLineCommand2D expected = RecordedLine(surface);
        Assert.Equal(-1, expected.Start.Y);
        using UiDrawingScene2D adapter = surface.CreateDrawingScene();
        adapter.Update();
        using DrawingSnapshot2D snapshot = adapter.Scene.CaptureSnapshot();
        DrawingSceneEntry2D entry = Assert.Single(((IDrawingSceneSource2D)snapshot).Entries, e => e.Content.Count > 0);
        DrawLineCommand2D line = Assert.IsType<DrawLineCommand2D>(Assert.Single(entry.Content.Commands));
        Assert.True(entry.Visible);
        Assert.Equal(Vector2.Transform(expected.Start, expected.State.Transform), Vector2.Transform(line.Start, line.State.Transform * entry.Transform));
        Assert.Equal(Vector2.Transform(expected.End, expected.State.Transform), Vector2.Transform(line.End, line.State.Transform * entry.Transform));
    }

    private static DrawLineCommand2D RecordedLine(UiSurface surface)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        return Assert.IsType<DrawLineCommand2D>(Assert.Single(canvas.End().Commands));
    }

    private static ChartSeries Make(ChartPoint[] points) => new("curve", "Curve", points, new(0.2f, 0.6f, 1, 1));
}
