using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Input.Abstractions;
using Lumyte.Signals;
using Lumyte.Tests;
using Lumyte.UI.Media;
using Xunit;
using static Lumyte.UI.Charts.Compose;

namespace Lumyte.UI.Charts.Tests;

/// <summary>Checks optional chart inspection without pointer capture or plot regeneration.</summary>
public sealed class ChartInspectionTests
{
    private static readonly ChartViewport _bounds = new(0, 10, 0, 10);

    /// <summary>Hover selects observations within a logical distance and clears outside the chart.</summary>
    [Fact]
    public void HoverIsNonCapturingAndClearsOnExit()
    {
        var labels = new Labels();
        using UiSurface surface = Surface(labels);
        surface.UpdateLayout();
        Assert.False(surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(104, 52))));
        Assert.Equal(5, Selection(surface)!.Y);
        Assert.Single(labels.Values);
        Assert.False(surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(250, 50))));
        Assert.Null(Selection(surface));
        Assert.False(surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(250, 50))));
    }

    /// <summary>Only observed points, not points interpolated along a line, can be selected.</summary>
    [Fact]
    public void DoesNotInterpolateOrSelectOutsideRadius()
    {
        using var surface = new UiSurface(LineChart(viewport: _bounds, series: new[] { Series(new(0, 0), new(10, 10)) }, inspection: new ChartInspection(new Labels())));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(100, 50)));
        Assert.Null(Selection(surface));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(10, 99)));
        Assert.Equal(0, Selection(surface)!.PointIndex);
    }

    /// <summary>Overlapping observations prefer the last painted series and point.</summary>
    [Fact]
    public void TiesPreferFrontmostObservation()
    {
        ChartSeries back = Series(new ChartPoint(5, 5));
        var front = new ChartSeries("front", "Front", new ChartPoint[] { new(5, 5), new(5, 5) }, new(1, 0, 0, 1));
        using var surface = new UiSurface(ScatterChart(viewport: _bounds, series: new[] { back, front }, inspection: new ChartInspection(new Labels())));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(100, 50)));
        ChartSelection selected = Assert.IsType<ScatterChartElement>(surface.RootElement).Selection!;
        Assert.Equal("front", selected.SeriesKey);
        Assert.Equal(1, selected.PointIndex);
    }

    /// <summary>Keyboard traversal respects input order while skipping missing and clipped observations.</summary>
    [Fact]
    public void KeyboardNavigatesObservedPointsAndEscapeClears()
    {
        using var surface = new UiSurface(LineChart(viewport: _bounds, series: new[] { Series(new(2, 2), new(3, null), new(8, 8), new(20, 5)) }, inspection: new ChartInspection(new Labels())));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        SendKey(surface, Key.Tab);
        Assert.Same(surface.RootElement, surface.FocusedElement);
        SendKey(surface, Key.ArrowRight);
        Assert.Equal(0, Selection(surface)!.PointIndex);
        SendKey(surface, Key.ArrowRight);
        Assert.Equal(2, Selection(surface)!.PointIndex);
        SendKey(surface, Key.End);
        Assert.Equal(2, Selection(surface)!.PointIndex);
        SendKey(surface, Key.Home);
        Assert.Equal(0, Selection(surface)!.PointIndex);
        SendKey(surface, Key.Escape);
        Assert.Null(Selection(surface));
    }

    /// <summary>Axis and legend regions never use the plot's unadjusted outer coordinates.</summary>
    [Fact]
    public void UsesActualPlotAfterAxesAndLegendLayout()
    {
        var labels = new Labels();
        using var surface = new UiSurface(LineChart(viewport: _bounds, series: new[] { Series(new ChartPoint(5, 5)) }, axes: new ChartAxes(labels), legend: new ChartLegendOptions(labels), inspection: new ChartInspection(labels)));
        surface.SetViewport(new(400, 240));
        surface.UpdateLayout();
        UiElement plot = Descendants(surface.RootElement).Single(node => node is LinePlotElement);
        Vector2 position = Origin(plot) + (plot.ContentSize / 2);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, position));
        Assert.NotNull(Selection(surface));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(1, 1)));
        Assert.Null(Selection(surface));
        Assert.Equal(272, plot.ContentSize.X);
    }

    /// <summary>Hover invalidates only the overlay, preserving retained line recordings.</summary>
    [Fact]
    public void HoverDoesNotRebuildPlotGeometry()
    {
        using UiSurface surface = Surface(new Labels());
        using UiDrawingScene2D scene = surface.CreateDrawingScene();
        scene.Update();
        UiElement plot = Descendants(surface.RootElement).Single(node => node is LinePlotElement);
        using DrawingSnapshot2D before = scene.Scene.CaptureSnapshot();
        DrawingSceneObservation2D line = Assert.Single(before.ObservedEntries(), entry => entry.ViewportBounds is not null && entry.Content.Count > 0);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(100, 50)));
        scene.Update();
        using DrawingSnapshot2D after = scene.Scene.CaptureSnapshot();
        DrawingSceneObservation2D retained = Assert.Single(after.ObservedEntries(), entry => entry.Node == line.Node);
        Assert.NotNull(Selection(surface));
        Assert.Same(plot, Descendants(surface.RootElement).Single(node => node is LinePlotElement));
        Assert.Same(line.Content, retained.Content);
        Assert.Equal(line.ContentRevision, retained.ContentRevision);
        scene.Update();
        Assert.Equal(0, scene.LastRecordingCount);
    }

    /// <summary>Dataset replacement clears stale point selections without replacing the owner.</summary>
    [Fact]
    public void DataUpdatesAndFocusLossClearSelection()
    {
        var data = Signal.Create<IReadOnlyList<ChartSeries>>(new[] { Series(new ChartPoint(5, 5)) });
        using var surface = new UiSurface(LineChart(viewport: _bounds, series: data, inspection: new ChartInspection(new Labels())));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        UiElement owner = surface.RootElement;
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(100, 50)));
        Assert.NotNull(Selection(surface));
        surface.Dispatch(new UiFocusLostInput());
        Assert.Null(Selection(surface));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(100, 50)));
        data.Value = Array.Empty<ChartSeries>();
        surface.UpdateLayout();
        Assert.Null(Selection(surface));
        Assert.Same(owner, surface.RootElement);
    }

    /// <summary>Invalid inspection options are rejected before use.</summary>
    [Fact]
    public void RejectsInvalidOptions()
    {
        Assert.Throws<ArgumentNullException>(() => new ChartInspection(null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartInspection(new Labels(), hitRadius: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartInspection(new Labels(), hitRadius: float.NaN));
    }

    /// <summary>An older pointer's exit cannot remove the latest pointer's selected observation.</summary>
    [Fact]
    public void ExitFromOtherPointerKeepsLatestSelection()
    {
        using UiSurface surface = Surface(new Labels());
        surface.UpdateLayout();
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(100, 50)));
        surface.Dispatch(new UiPointerInput(2, UiPointerPhase.Move, new(199, 1)));
        Assert.Equal(2, Selection(surface)!.PointIndex);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(250, 50)));
        Assert.Equal(2, Selection(surface)!.PointIndex);
        surface.Dispatch(new UiPointerInput(2, UiPointerPhase.Move, new(250, 50)));
        Assert.Null(Selection(surface));
    }

    private static UiSurface Surface(Labels labels)
    {
        var surface = new UiSurface(LineChart(viewport: _bounds, series: new[] { Series(new(0, 0), new(5, 5), new(10, 10)) }, inspection: new ChartInspection(labels)));
        surface.SetViewport(new(200, 100));
        return surface;
    }

    private static ChartSelection? Selection(UiSurface surface) => ((LineChartElement)surface.RootElement).Selection;

    private static ChartSeries Series(params ChartPoint[] points) => new("series", "Values", points, new(0, 0, 1, 1));

    private static void SendKey(UiSurface surface, Key key)
    {
        surface.Dispatch(new UiKeyInput(key, true));
        surface.Dispatch(new UiKeyInput(key, false));
    }

    private static IEnumerable<UiElement> Descendants(UiElement node)
    {
        yield return node;
        foreach (UiElement child in node.Children)
        {
            foreach (UiElement descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    private static Vector2 Origin(UiElement node)
    {
        Vector2 result = Vector2.Zero;
        for (UiElement? current = node; current?.Parent is not null; current = current.Parent)
        {
            result += new Vector2(current.Bounds.X + current.ContentBounds.X, current.Bounds.Y + current.ContentBounds.Y);
        }

        return result;
    }

    private sealed class Labels : ITextLayoutProvider
    {
        internal List<string> Values { get; } = [];

        public TextLayout2D CreateLayout(string value, float maximumWidth, Lumyte.UI.Styling.TextStyle? style = null)
        {
            Values.Add(value);
            return TextLayout2D.FromDrawings(value, new(0, 0, Math.Min(80, maximumWidth), 12), new(0, 0, Math.Min(80, maximumWidth), 12), 1, Array.Empty<TextDrawing2D>());
        }
    }
}
