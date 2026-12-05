using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Signals;
using Xunit;
using static Lumyte.UI.Charts.Compose;

namespace Lumyte.UI.Charts.Tests;

/// <summary>Checks immutable data, clipping and retained UI updates without a GPU.</summary>
public sealed class TimeSeriesTests
{
    private static readonly DateTimeOffset _epoch = DateTimeOffset.UnixEpoch;
    private static readonly TimeSeriesViewport _bounds = new(_epoch, _epoch.AddSeconds(10), 0, 10);

    /// <summary>Copies caller data and preserves missing observations.</summary>
    [Fact]
    public void SeriesCopiesInput()
    {
        TimeSeriesPoint[] points = [new(_epoch, 1), new(_epoch.AddSeconds(1), null)];
        TimeSeries series = Make(points);
        points[0] = new(_epoch, 9);
        Assert.Equal(1d, series.Points[0].Value);
        Assert.Null(series.Points[1].Value);
    }

    /// <summary>Rejects unordered timestamps and nonfinite values.</summary>
    [Fact]
    public void RejectsInvalidData()
    {
        Assert.Throws<ArgumentException>(() => Make([new(_epoch, 1), new(_epoch, 2)]));
        Assert.Throws<ArgumentException>(() => Make([new(_epoch, double.NaN)]));
        Assert.Throws<ArgumentException>(() => Make([new(_epoch, double.PositiveInfinity)]));
        Assert.Throws<ArgumentException>(() => Make([new(_epoch, 1), new(_epoch.AddSeconds(-1), 2)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TimeSeriesViewport(_epoch, _epoch, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TimeSeriesViewport(_epoch, _epoch.AddSeconds(1), 1, 1));
    }

    /// <summary>Missing values split the line and never imply zero.</summary>
    [Fact]
    public void GapsBreakLines()
    {
        TimeSeries series = Make([new(_epoch, 1), new(_epoch.AddSeconds(1), 2), new(_epoch.AddSeconds(2), null), new(_epoch.AddSeconds(3), 4)]);
        Assert.Single(TimeSeriesGeometry.Build(series, _bounds));
        Assert.Empty(TimeSeriesGeometry.Build(Make([]), _bounds));
        Assert.Empty(TimeSeriesGeometry.Build(Make([new(_epoch, 1)]), _bounds));
    }

    /// <summary>Outside samples retain their actual intersections, not clamped plateaus.</summary>
    [Fact]
    public void ClipsTimeAndValueBounds()
    {
        TimeSeries acrossTime = Make([new(_epoch.AddSeconds(-10), 5), new(_epoch.AddSeconds(20), 5)]);
        ChartSegment horizontal = Assert.Single(TimeSeriesGeometry.Build(acrossTime, _bounds));
        Assert.Equal(new Vector2(0, 0.5f), horizontal.Start);
        Assert.Equal(new Vector2(1, 0.5f), horizontal.End);
        TimeSeries acrossValue = Make([new(_epoch, -5), new(_epoch.AddSeconds(10), 15)]);
        ChartSegment diagonal = Assert.Single(TimeSeriesGeometry.Build(acrossValue, _bounds));
        Assert.Equal(new Vector2(0.25f, 1), diagonal.Start);
        Assert.Equal(new Vector2(0.75f, 0), diagonal.End);
        Assert.Empty(TimeSeriesGeometry.Build(Make([new(_epoch, 11), new(_epoch.AddSeconds(10), 12)]), _bounds));
    }

    /// <summary>Offsets represent instants, not a second wall-clock coordinate system.</summary>
    [Fact]
    public void UsesUtcInstants()
    {
        TimeSeries series = Make([new(_epoch.ToOffset(TimeSpan.FromHours(9)), 0), new(_epoch.AddSeconds(10), 10)]);
        ChartSegment segment = Assert.Single(TimeSeriesGeometry.Build(series, _bounds));
        Assert.Equal(new Vector2(0, 1), segment.Start);
        Assert.Equal(new Vector2(1, 0), segment.End);
    }

    /// <summary>Read-only charts preserve identity during signal updates and record finite lines.</summary>
    [Fact]
    public void SignalsPreserveElementAndRecording()
    {
        var viewport = Signal.Create(_bounds);
        TimeSeries series = Make([new(_epoch, 0), new(_epoch.AddSeconds(10), 10)]);
        using var surface = new UiSurface(TimeSeriesChart(viewport: viewport, series: new[] { series }, width: 200, height: 100, focusable: true));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        UiElement element = surface.RootElement;
        viewport.Value = new(_epoch, _epoch.AddSeconds(20), 0, 20);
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
        UiAutomationNode node = Assert.Single(surface.CaptureAutomationSnapshot().Nodes);
        Assert.False(node.IsFocusable);
        Assert.Equal(UiAutomationActions.None, node.Actions);
    }

    /// <summary>Duplicate series keys and unsupported geometry fail before declaration publication.</summary>
    [Fact]
    public void InvalidRebuildPreservesPublishedTree()
    {
        TimeSeries series = Make([new(_epoch, 0), new(_epoch.AddSeconds(10), 10)]);
        using var surface = new UiSurface(TimeSeriesChart(viewport: _bounds, series: new[] { series }));
        UiElement before = surface.RootElement;
        Assert.ThrowsAny<ArgumentException>(() =>
        {
            surface.Rebuild(TimeSeriesChart(viewport: _bounds, series: new[] { series, series }));
            surface.UpdateTree();
        });
        Assert.Same(before, surface.RootElement);
    }

    /// <summary>Zero-size bodies produce no lines.</summary>
    [Fact]
    public void ZeroSizeDoesNotRecord()
    {
        using var surface = new UiSurface(TimeSeriesChart(viewport: _bounds, series: new[] { Make([new(_epoch, 0), new(_epoch.AddSeconds(10), 10)]) }, width: 0, height: 0));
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
        TimeSeries[] input = [Make([new(_epoch, 0), new(_epoch.AddSeconds(10), 10)])];
        Compose.Definitions.TimeSeriesChart declaration = TimeSeriesChart(viewport: _bounds, series: input);
        input[0] = null!;
        using var first = new UiSurface(declaration);
        first.SetViewport(new(200, 100));
        first.UpdateLayout();
        var data = Signal.Create<IReadOnlyList<TimeSeries>>(declaration.Series);
        using var surface = new UiSurface(TimeSeriesChart(viewport: _bounds, series: data));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        UiElement element = surface.RootElement;
        data.Value = Array.Empty<TimeSeries>();
        surface.UpdateLayout();
        Assert.Same(element, surface.RootElement);
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Arithmetic overflow is rejected during tree preparation, not recording.</summary>
    [Fact]
    public void RejectsUnsupportedProjectionBeforePublication()
    {
        TimeSeries extreme = Make([new(_epoch, -double.MaxValue), new(_epoch.AddSeconds(10), double.MaxValue)]);
        Assert.Throws<ArgumentOutOfRangeException>(() => new UiSurface(TimeSeriesChart(viewport: new TimeSeriesViewport(_epoch, _epoch.AddSeconds(10), 0, 1), series: new[] { extreme })));
    }

    private static TimeSeries Make(TimeSeriesPoint[] points) => new("cpu", "CPU", points, new(0.2f, 0.6f, 1, 1));
}
