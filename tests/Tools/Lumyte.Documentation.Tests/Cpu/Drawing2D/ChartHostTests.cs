using System.Numerics;
using Lumyte.Documentation.Examples;
using Lumyte.UI;
using Lumyte.UI.Charts;
using Xunit;
using static Lumyte.UI.Charts.Compose;

namespace Lumyte.Documentation.Tests.Drawing2D;

/// <summary>Checks the chart factories consumed by the existing drawing host.</summary>
public sealed class ChartHostTests
{
    private const string Document = "features/ui/charts/line-chart.md#";

    /// <summary>Every documented chart is available through the shared catalog.</summary>
    /// <param name="id">Documented example key.</param>
    [Theory]
    [InlineData("first-line")]
    [InlineData("gaps-and-order")]
    [InlineData("shared-dashboard")]
    public void CatalogRecordsAndDisposesCharts(string id)
    {
        using DrawingExample2D example = DrawingExampleCatalog.Create(Document + id);
        Assert.True(example.Record().Count > 0);
        example.Dispose();
        Assert.Throws<ObjectDisposedException>(() => example.Record());
    }

    /// <summary>Range and layout changes stay local, and restart restores the initial state.</summary>
    [Fact]
    public void DashboardFactoriesDoNotShareState()
    {
        using DrawingExample2D first = DrawingExampleCatalog.Create(Document + "shared-dashboard");
        using DrawingExample2D second = DrawingExampleCatalog.Create(Document + "shared-dashboard");
        first.MovePointer(new Vector2(320, 0));
        first.Click();
        Assert.Equal(new Vector2(30, 90), first.Snapshot.Position);
        Assert.Equal(Vector2.Zero, second.Snapshot.Position);
        Assert.True(first.Record().Count > 0);
        first.Dispose();
        using DrawingExample2D replacement = DrawingExampleCatalog.Create(Document + "shared-dashboard");
        Assert.Equal(Vector2.Zero, replacement.Snapshot.Position);
        Assert.Equal(0, replacement.Snapshot.Revision);
    }

    /// <summary>Raw preview input preserves contact identity and reaches the mounted chart.</summary>
    [Fact]
    public void PreviewForwardsTouchAndWheelWithoutRecreatingChart()
    {
        ChartViewport initial = new(0, 10, 0, 100);
        ChartViewport? changed = null;
        using DrawingExample2D example = UiPreview.Show(() => LineChart(
            viewport: initial,
            navigation: new ChartNavigation(),
            onViewportChanged: value => changed = value,
            width: 320,
            height: 180));
        Assert.True(example.AcceptsInput);
        example.Dispatch(new UiPointerInput(11, UiPointerPhase.Down, new(100, 90)) { Device = UiPointerDevice.Touch });
        example.Dispatch(new UiPointerInput(22, UiPointerPhase.Down, new(220, 90)) { Device = UiPointerDevice.Touch });
        example.Dispatch(new UiPointerInput(11, UiPointerPhase.Move, new(70, 90)) { Device = UiPointerDevice.Touch });
        example.Dispatch(new UiPointerInput(22, UiPointerPhase.Move, new(250, 90)) { Device = UiPointerDevice.Touch });
        Assert.NotNull(changed);
        Assert.True(changed.MaximumX - changed.MinimumX < 10);
        example.Dispatch(new UiFocusLostInput());
        ChartViewport afterCancel = changed;
        example.Dispatch(new UiPointerInput(11, UiPointerPhase.Move, new(20, 90)) { Device = UiPointerDevice.Touch });
        Assert.Equal(afterCancel, changed);
        example.Dispatch(new UiWheelInput(new(160, 90), new(0, 100)));
        Assert.NotEqual(afterCancel, changed);
        _ = example.Record();
        example.Dispose();
        Assert.Throws<ObjectDisposedException>(() => example.Dispatch(new UiFocusLostInput()));
    }

    /// <summary>Virtual list realization and per-chart data virtualization remain independently bounded.</summary>
    [Fact]
    public void VirtualListRealizesOnlyNearbyIndexedCharts()
    {
        var series = new ChartSeries("s", "Source", Enumerable.Range(0, 100_000).Select(i => new ChartPoint(i, Math.Sin(i))), new(0, 0, 1, 1), virtualize: true);
        int templates = 0;
        using var surface = new UiSurface(Lumyte.UI.Collections.Compose.ListBox<int>(
            items: Enumerable.Range(0, 1000).ToArray(),
            keySelector: i => i.ToString(System.Globalization.CultureInfo.InvariantCulture),
            itemTemplate: _ =>
            {
                templates++;
                return LineChart(viewport: new ChartViewport(40_000, 40_100, -2, 2), series: new[] { series }, width: 200, height: 180);
            },
            virtualization: new Lumyte.UI.Collections.UiItemVirtualization(180, 1),
            width: 200,
            height: 360));
        surface.SetViewport(new(200, 360));
        surface.UpdateLayout();
        Assert.InRange(templates, 2, 4);
        Lumyte.UI.Collections.ListBoxElement<int> list = Assert.IsType<Lumyte.UI.Collections.ListBoxElement<int>>(surface.RootElement);
        Assert.True(list.BringIntoView("999"));
        surface.UpdateLayout();
        Assert.InRange(templates, 4, 8);
        Assert.Equal(100_000, series.Points.Count);
    }
}
