using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Mathematics.Colors;
using Lumyte.Signals;
using Lumyte.UI.Media;
using Lumyte.Virtualization;
using Xunit;
using static Lumyte.UI.Charts.Compose;

namespace Lumyte.UI.Charts.Tests;

/// <summary>Checks indexed chart pages using the common virtual-scroll owner.</summary>
public sealed class ChartDataViewportTests
{
    /// <summary>A narrow window of a million observations prepares only nearby pages.</summary>
    [Fact]
    public void MillionPointsUseOnlyVisiblePagesAndReuseThem()
    {
        ChartSeries series = Make(1_000_000);
        using var window = new ChartDataViewport(series);
        window.Update(new(500_000, 500_100, -2, 2), 1000);
        Drain(window);
        ChartSeries sampled = window.CreateSeries();
        Assert.InRange(sampled.Points.Count, 102, 256);
        Assert.Contains(sampled.Points, point => point.X < 500_000);
        Assert.Contains(sampled.Points, point => point.X > 500_100);
        Assert.InRange(window.Builds, 1, 8);
        long builds = window.Builds;
        window.Update(new(500_001, 500_101, -20, 20), 1000);
        Drain(window);
        Assert.Equal(builds, window.Builds);
        Assert.Same(sampled, window.CreateSeries());
        Assert.InRange(window.CpuBytes, 1, 32 << 20);
    }

    /// <summary>Overview level of detail retains spikes, troughs, gaps and original identities.</summary>
    [Fact]
    public void OverviewKeepsExtremaAndEveryGap()
    {
        ChartPoint[] points = Enumerable.Range(0, 100_000).Select(i => new ChartPoint(i, Math.Sin(i))).ToArray();
        points[3456] = new(3456, 500);
        points[6789] = new(6789, -500);
        points[5000] = new(5000, null);
        points[5001] = new(5001, null);
        var series = new ChartSeries("s", "Source", points, SRgba<float>.Black, virtualize: true);
        using var window = new ChartDataViewport(series);
        window.Update(new(0, 99_999, -1000, 1000), 100);
        Drain(window);
        ChartSeries sampled = window.CreateSeries();
        Assert.InRange(sampled.Points.Count, 1, 1200);
        Assert.Contains(points[3456], sampled.Points);
        Assert.Contains(points[6789], sampled.Points);
        Assert.Contains(points[5000], sampled.Points);
        Assert.Contains(points[5001], sampled.Points);
        Assert.Contains(points[4999], sampled.Points);
        Assert.Contains(points[5002], sampled.Points);
        Assert.Equal(sampled.Points.OrderBy(point => point.X), sampled.Points);
        Assert.Equal(100_000, series.Points.Count);
        using VirtualVisibleSnapshot<int, IReadOnlyList<int>> snapshot = window.AcquireVisible();
        foreach (int index in snapshot.Items.SelectMany(page => page.Value!))
        {
            Assert.Equal(points[index], series.Points[index]);
        }
    }

    /// <summary>Zoom changes the page resolution while snapshots retain their original content.</summary>
    [Fact]
    public void ZoomReleasesOldCacheButNotPinnedSnapshot()
    {
        using var window = new ChartDataViewport(Make(100_000));
        window.Update(new(0, 99_999, -2, 2), 100);
        Drain(window);
        using VirtualVisibleSnapshot<int, IReadOnlyList<int>> old = window.AcquireVisible();
        int[] indices = old.Items.SelectMany(page => page.Value!).ToArray();
        window.Update(new(50_000, 50_010, -2, 2), 100);
        Drain(window);
        Assert.Contains(window.CreateSeries().Points, point => point.X == 50_005);
        Assert.Equal(indices, old.Items.SelectMany(page => page.Value!));
        window.Dispose();
        Assert.Equal(indices, old.Items.SelectMany(page => page.Value!));
        Assert.Throws<ObjectDisposedException>(() => window.Update(new(0, 1, 0, 1), 100));
    }

    /// <summary>Insufficient budgets never become a silently truncated chart.</summary>
    [Fact]
    public void BudgetLimitsAreExplicit()
    {
        using var window = new ChartDataViewport(Make(10_000), new() { MaxEntries = 4, MaxCpuBytes = 1 });
        window.Update(new(10, 100, -2, 2), 100);
        Drain(window);
        using VirtualVisibleSnapshot<int, IReadOnlyList<int>> snapshot = window.AcquireVisible();
        Assert.False(snapshot.IsComplete);
        Assert.Contains(snapshot.Items, page => page.State == VirtualItemState.BudgetLimited);
        Assert.Throws<InvalidOperationException>(() => window.CreateSeries());
        Assert.Equal(0, window.CpuBytes);
    }

    /// <summary>Empty and hidden charts do not request content.</summary>
    [Fact]
    public void EmptyAndZeroWidthDoNotBuild()
    {
        using var empty = new ChartDataViewport(Make(0));
        empty.Update(new(0, 10, -2, 2), 100);
        Drain(empty);
        Assert.Empty(empty.CreateSeries().Points);
        using var hidden = new ChartDataViewport(Make(100));
        hidden.Update(new(0, 10, -2, 2), 0);
        Drain(hidden);
        Assert.Empty(hidden.CreateSeries().Points);
        Assert.Equal(0, hidden.Builds);
    }

    /// <summary>Indexed series reject descending X; ordinary series retain arbitrary path order.</summary>
    [Fact]
    public void OptInPreservesExistingSeriesContract()
    {
        ChartPoint[] points = [new(2, 1), new(1, 1)];
        Assert.False(new ChartSeries("s", "s", points, SRgba<float>.Black).IsVirtualized);
        Assert.Throws<ArgumentException>(() => new ChartSeries("s", "s", points, SRgba<float>.Black, virtualize: true));
        Assert.Throws<ArgumentException>(() => new ChartDataViewport(new("s", "s", points, SRgba<float>.Black)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartDataViewport(Make(2), new() { MaxEntries = 0 }));
        using var window = new ChartDataViewport(Make(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => window.Update(new(0, 1, 0, 1), float.NaN));
    }

    /// <summary>Ordinary and retained UI paths both draw bounded geometry while pan and zoom remain functional.</summary>
    [Fact]
    public void MountedChartVirtualizesBothDrawingPaths()
    {
        ChartSeries series = Make(100_000);
        var range = Signal.Create(new ChartViewport(0, 99_999, -2, 2));
        using var surface = new UiSurface(LineChart(viewport: range, series: new[] { series }, navigation: new ChartNavigation(), width: 200, height: 100));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        UiElement element = surface.RootElement;
        var canvas = new Canvas2D();
        canvas.Begin();
        surface.Record(canvas);
        Assert.InRange(canvas.End().Count, 1, 2000);
        using UiDrawingScene2D scene = surface.CreateDrawingScene();
        scene.Update();
        using (DrawingSnapshot2D snapshot = scene.Scene.CaptureSnapshot())
        {
            int commands = ((IDrawingSceneSource2D)snapshot).Entries.Sum(entry => entry.Content.Count);
            Assert.InRange(commands, 1, 2000);
        }

        range.Value = new(40_000, 40_100, -2, 2);
        scene.Update();
        Assert.Same(element, surface.RootElement);
        Assert.True(surface.Dispatch(new UiWheelInput(new(100, 50), new(0, -100))));
        scene.Update();
        Assert.True(((LineChartElement)element).Viewport!.MaximumX - ((LineChartElement)element).Viewport!.MinimumX < 100);
        scene.Update();
        Assert.Equal(0, scene.LastRecordingCount);
        surface.Rebuild(LineChart(viewport: range, series: Array.Empty<ChartSeries>()));
        scene.Update();
        using DrawingSnapshot2D cleared = scene.Scene.CaptureSnapshot();
        Assert.Equal(0, ((IDrawingSceneSource2D)cleared).Entries.Sum(entry => entry.Content.Count));
    }

    /// <summary>Inspection retains the original point index rather than a reduced drawing-series index.</summary>
    [Fact]
    public void HoverUsesOriginalObservationIdentity()
    {
        var series = new ChartSeries("s", "Source", Enumerable.Range(0, 100_000).Select(i => new ChartPoint(i, 5)), SRgba<float>.Black, virtualize: true);
        using var surface = new UiSurface(LineChart(viewport: new ChartViewport(50_000, 50_100, 0, 10), series: new[] { series }, inspection: new ChartInspection(new Labels(), hitRadius: 0.1f), width: 200, height: 100));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(100, 50)));
        ChartSelection selected = ((LineChartElement)surface.RootElement).Selection!;
        Assert.Equal(50_050, selected.PointIndex);
        Assert.Equal(50_050, selected.X);
        Assert.Equal(5, selected.Y);
    }

    /// <summary>Duplicate X observations and gaps crossing page boundaries preserve their source ordering.</summary>
    [Fact]
    public void DuplicateXAndPageBoundaryGapsRemainExactAtFullResolution()
    {
        ChartPoint[] points = Enumerable.Range(0, 200).Select(i => new ChartPoint(i / 2, i is 63 or 64 or 65 ? null : i)).ToArray();
        var series = new ChartSeries("s", "s", points, SRgba<float>.Black, virtualize: true);
        using var window = new ChartDataViewport(series);
        window.Update(new(0, 100, -1, 201), 1000);
        Drain(window);
        Assert.Equal(points, window.CreateSeries().Points);
        window.Update(new(-100, -50, -1, 201), 1000);
        Drain(window);
        Assert.Empty(LineChartGeometry.Build(window.CreateSeries(), new(-100, -50, -1, 201)));
        window.Update(new(200, 250, -1, 201), 1000);
        Drain(window);
        Assert.Empty(LineChartGeometry.Build(window.CreateSeries(), new(200, 250, -1, 201)));
    }

    /// <summary>Repeated zooms cannot escape one page budget while old snapshots are pinned.</summary>
    [Fact]
    public void PinnedOldLevelsShareOneBudget()
    {
        using var window = new ChartDataViewport(Make(100_000), new() { MaxEntries = 128, MaxCpuBytes = 32_768 });
        var snapshots = new List<VirtualVisibleSnapshot<int, IReadOnlyList<int>>>();
        try
        {
            foreach (int width in new[] { 50, 100, 200, 400 })
            {
                window.Update(new(0, 99_999, -2, 2), width);
                Drain(window);
                snapshots.Add(window.AcquireVisible());
                Assert.InRange(window.CpuBytes, 0, 32_768);
            }
        }
        finally
        {
            foreach (VirtualVisibleSnapshot<int, IReadOnlyList<int>> snapshot in snapshots)
            {
                snapshot.Dispose();
            }
        }
    }

    private static ChartSeries Make(int count) => new("s", "Source", Enumerable.Range(0, count).Select(i => new ChartPoint(i, Math.Sin(i))), SRgba<float>.Black, virtualize: true);

    private static void Drain(ChartDataViewport window)
    {
        for (int i = 0; i < 512; i++)
        {
            if (!window.Advance(TimeSpan.FromSeconds(1)))
            {
                return;
            }
        }

        throw new InvalidOperationException("Virtual page work failed to settle.");
    }

    private sealed class Labels : ITextLayoutProvider
    {
        public TextLayout2D CreateLayout(string value, float maximumWidth, Lumyte.UI.Styling.TextStyle? style = null) =>
            TextLayout2D.FromDrawings(value, new(0, 0, 10, 12), new(0, 0, 10, 12), 1, Array.Empty<TextDrawing2D>());
    }
}
