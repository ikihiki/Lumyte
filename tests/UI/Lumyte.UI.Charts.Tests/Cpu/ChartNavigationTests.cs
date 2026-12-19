using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Signals;
using Lumyte.Tests;
using Lumyte.UI.Media;
using Xunit;
using static Lumyte.UI.Charts.Compose;

namespace Lumyte.UI.Charts.Tests;

/// <summary>Checks owned Cartesian ranges, axis selection and nonintrusive opt-in navigation.</summary>
public sealed class ChartNavigationTests
{
    private static readonly ChartViewport _bounds = new(0, 10, 0, 20);
    private static readonly ChartSeries[] _series = [new("data", "Data", new ChartPoint[] { new(0, 0), new(10, 20) }, new(0, 0, 1, 1))];

    /// <summary>Wheel zoom keeps the data value beneath the pointer fixed on both concrete charts.</summary>
    /// <param name="scatter">Whether to use a scatter chart.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WheelZoomPreservesAnchorAndPublishesRange(bool scatter)
    {
        ChartViewport? notified = null;
        using UiSurface surface = Create(scatter, new(), viewport => notified = viewport);
        Assert.True(surface.Dispatch(new UiWheelInput(new(50, 75), new(0, -100))));
        ChartViewport changed = Range(surface);
        Assert.Equal(changed, notified);
        Assert.True(changed.MaximumX - changed.MinimumX < 10);
        Assert.Equal(2.5, changed.MinimumX + (0.25 * (changed.MaximumX - changed.MinimumX)), 10);
        Assert.Equal(5, changed.MinimumY + (0.25 * (changed.MaximumY - changed.MinimumY)), 10);
        surface.UpdateLayout();
        Assert.Equal(changed, Range(surface));
        Assert.Equal(_bounds, scatter ? ((Compose.Definitions.ScatterChart)surface.RootElement.Widget).Viewport : ((Compose.Definitions.LineChart)surface.RootElement.Widget).Viewport);
    }

    /// <summary>Dragging keeps independent per-axis spans and releases its terminal capture.</summary>
    /// <param name="scatter">Whether to use a scatter chart.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DragPansAndReleasesCapture(bool scatter)
    {
        using UiSurface surface = Create(scatter, new());
        Assert.True(surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(100, 50))));
        Assert.True(surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(140, 60))));
        Assert.Equal(new ChartViewport(-2, 8, 2, 22), Range(surface));
        surface.UpdateLayout();
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(160, 70)));
        Assert.Equal(new ChartViewport(-3, 7, 4, 24), Range(surface));
        Assert.True(surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(250, 150))));
        ChartViewport settled = Range(surface);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(180, 80)));
        Assert.Equal(settled, Range(surface));
    }

    /// <summary>A drag returning to its initial location restores its initial range after passing the slop.</summary>
    [Fact]
    public void DragCanReturnInsideInitialSlop()
    {
        using UiSurface surface = Create(false, new());
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(100, 50)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(140, 50)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(100, 50)));
        Assert.Equal(_bounds, Range(surface));
    }

    /// <summary>Opt-out charts leave wheel and drag input available to ancestors.</summary>
    [Fact]
    public void DefaultLeavesInputUnhandled()
    {
        using UiSurface surface = Create(false, null);
        Assert.False(surface.Dispatch(new UiWheelInput(new(50, 50), new(0, -100))));
        Assert.False(surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(100, 50))));
        Assert.Equal(_bounds, Range(surface));
    }

    /// <summary>Axis masks keep disabled dimensions exact while allowing independent pan and zoom.</summary>
    [Fact]
    public void AxisMasksAreIndependent()
    {
        using UiSurface surface = Create(false, new(ChartNavigationAxes.Y, ChartNavigationAxes.X));
        surface.Dispatch(new UiWheelInput(new(100, 50), new(0, -100)));
        Assert.Equal(0, Range(surface).MinimumY);
        Assert.Equal(20, Range(surface).MaximumY);
        ChartViewport zoomed = Range(surface);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(100, 50)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(160, 75)));
        Assert.Equal(zoomed.MinimumX, Range(surface).MinimumX);
        Assert.Equal(zoomed.MaximumX, Range(surface).MaximumX);
        Assert.Equal(5, Range(surface).MinimumY);
    }

    /// <summary>Cancellation stops a drag without rolling back already published observations.</summary>
    [Fact]
    public void CancelAndTouchDoNotContinueMouseDrag()
    {
        using UiSurface surface = Create(false, new());
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(100, 50)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(120, 50)));
        ChartViewport moved = Range(surface);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Cancel, default));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(160, 50)));
        Assert.Equal(moved, Range(surface));
        Assert.True(surface.Dispatch(new UiPointerInput(2, UiPointerPhase.Down, new(100, 50)) { Device = UiPointerDevice.Touch }));
    }

    /// <summary>Explicit application range updates supersede the locally navigated range.</summary>
    [Fact]
    public void ExplicitSignalUpdateOverridesOwnedRange()
    {
        var bounds = Signal.Create(_bounds);
        var options = new ChartNavigation();
        using var surface = new UiSurface(LineChart(viewport: bounds, series: _series, navigation: options));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        surface.Dispatch(new UiWheelInput(new(100, 50), new(0, -100)));
        surface.UpdateLayout();
        ChartViewport explicitRange = new(-100, 100, -200, 200);
        bounds.Value = explicitRange;
        surface.UpdateLayout();
        Assert.Equal(explicitRange, Range(surface));
    }

    /// <summary>A controlled range callback can update its Signal without corrupting content publication.</summary>
    [Fact]
    public void CallbackCanSynchronizeExternalRange()
    {
        var bounds = Signal.Create(_bounds);
        using var surface = new UiSurface(LineChart(viewport: bounds, series: _series, navigation: new ChartNavigation(), onViewportChanged: viewport => bounds.Value = viewport));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        surface.Dispatch(new UiWheelInput(new(100, 50), new(0, -100)));
        surface.UpdateLayout();
        Assert.Equal(bounds.Value, Range(surface));
    }

    /// <summary>Publishing each drag range to a Signal must not interrupt the active gesture.</summary>
    [Fact]
    public void ControlledDragContinuesAfterLayout()
    {
        var bounds = Signal.Create(_bounds);
        var options = new ChartNavigation();
        using var surface = new UiSurface(LineChart(viewport: bounds, series: _series, navigation: options, onViewportChanged: viewport => bounds.Value = viewport));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(100, 50)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(120, 50)));
        surface.UpdateLayout();
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(140, 50)));
        surface.UpdateLayout();
        Assert.Equal(new ChartViewport(-2, 8, 0, 20), Range(surface));
        Assert.Equal(bounds.Value, Range(surface));
    }

    /// <summary>Equivalent option values rebuilt by an application function preserve an active controlled drag.</summary>
    [Fact]
    public void ControlledBuilderCanRecreateEquivalentOptions()
    {
        var bounds = Signal.Create(_bounds);
        using var surface = new UiSurface(() => LineChart(viewport: bounds.Value, series: _series, navigation: new ChartNavigation(), onViewportChanged: viewport => bounds.Value = viewport));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(100, 50)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(120, 50)));
        surface.UpdateLayout();
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(140, 50)));
        surface.UpdateLayout();
        Assert.Equal(new ChartViewport(-2, 8, 0, 20), Range(surface));
    }

    /// <summary>Invalid geometry, absent axis masks and extreme numerical changes do not publish invalid bounds.</summary>
    [Fact]
    public void RejectsDisabledAndUnrepresentableOperations()
    {
        using UiSurface surface = Create(false, new(ChartNavigationAxes.None, ChartNavigationAxes.None));
        Assert.False(surface.Dispatch(new UiWheelInput(new(100, 50), new(0, -100))));
        Assert.False(surface.Dispatch(new UiWheelInput(new(300, 50), new(0, -100))));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartNavigation(zoomSensitivity: double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ChartNavigation((ChartNavigationAxes)8));
        Assert.Equal("zoomAxes", Assert.Throws<ArgumentOutOfRangeException>(() => new ChartNavigation(zoomAxes: (ChartNavigationAxes)8)).ParamName);
    }

    /// <summary>Gutters and legend space do not take wheel ownership, while the real plot anchors zoom.</summary>
    [Fact]
    public void AxesAndLegendUseInnerPlotGeometry()
    {
        var labels = new Labels();
        using var surface = new UiSurface(LineChart(viewport: _bounds, series: _series, navigation: new ChartNavigation(), axes: new ChartAxes(labels), legend: new ChartLegendOptions(labels)));
        surface.SetViewport(new(400, 240));
        surface.UpdateLayout();
        Assert.False(surface.Dispatch(new UiWheelInput(new(1, 1), new(0, -100))));
        Assert.Equal(_bounds, Range(surface));
        UiElement plot = Nodes(surface.RootElement).Single(node => node is LinePlotElement);
        Vector2 origin = Vector2.Zero;
        for (UiElement? node = plot; node?.Parent is not null; node = node.Parent)
        {
            origin += new Vector2(node.Bounds.X + node.ContentBounds.X, node.Bounds.Y + node.ContentBounds.Y);
        }

        Assert.True(surface.Dispatch(new UiWheelInput(origin + (plot.ContentSize / 2), new(0, -100))));
        ChartViewport view = Range(surface);
        Assert.Equal(5, (view.MinimumX + view.MaximumX) / 2, 8);
        Assert.Equal(10, (view.MinimumY + view.MaximumY) / 2, 8);
    }

    /// <summary>Pan with the same scale reuses the Scene-owned line commands.</summary>
    [Fact]
    public void PanPreservesRetainedLineGeometry()
    {
        using UiSurface surface = Create(false, new());
        using UiDrawingScene2D scene = surface.CreateDrawingScene();
        scene.Update();
        using DrawingSnapshot2D before = scene.Scene.CaptureSnapshot();
        DrawingSceneObservation2D entry = Assert.Single(before.ObservedEntries(), node => node.ViewportBounds is not null && node.Content.Count > 0);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(100, 50)));
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(140, 50)));
        scene.Update();
        using DrawingSnapshot2D after = scene.Scene.CaptureSnapshot();
        DrawingSceneObservation2D retained = Assert.Single(after.ObservedEntries(), node => node.Node == entry.Node);
        Assert.Same(entry.Content, retained.Content);
        Assert.Equal(entry.ContentRevision, retained.ContentRevision);
    }

    /// <summary>Overflowing zoom is rejected and leaves an extreme valid range unchanged.</summary>
    [Fact]
    public void OverflowDoesNotPublishRange()
    {
        ChartViewport bounds = new(0, 1e308, 0, 10);
        using var surface = new UiSurface(LineChart(viewport: bounds, navigation: new ChartNavigation()));
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        Assert.False(surface.Dispatch(new UiWheelInput(new(100, 50), new(0, 10000))));
        Assert.Equal(bounds, Range(surface));
    }

    /// <summary>Pointer focus must not scroll a clipped chart or change the gesture origin.</summary>
    /// <param name="scatter">Whether to use a scatter chart.</param>
    /// <param name="touch">Whether to use touch instead of a mouse.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void PointerFocusPreservesScrolledGesture(bool scatter, bool touch)
    {
        Widget chart = scatter
            ? ScatterChart(viewport: _bounds, navigation: new ChartNavigation(), width: 200, height: 300)
            : LineChart(viewport: _bounds, navigation: new ChartNavigation(), width: 200, height: 300);
        using var controller = new ScrollController();
        using var surface = new UiSurface(Lumyte.UI.CoreCompose.ScrollView(controller: controller, height: 100)[chart]);
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        controller.ScrollTo(50);
        surface.UpdateLayout();
        UiElement element = Nodes(surface.RootElement).Single(node => node is LineChartElement or ScatterChartElement);
        ChartViewport Current() => (element is LineChartElement line ? line.Viewport : ((ScatterChartElement)element).Viewport)!;
        UiPointerDevice device = touch ? UiPointerDevice.Touch : UiPointerDevice.Mouse;
        Assert.Null(surface.FocusedElement);
        Assert.True(surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(100, 50)) { Device = device }));
        surface.UpdateLayout();
        Assert.Same(element, surface.FocusedElement);
        Assert.Equal(50, controller.Offset);
        Assert.True(surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(100, 50)) { Device = device }));
        Assert.Equal(_bounds, Current());
        Assert.True(surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(120, 65)) { Device = device }));
        surface.UpdateLayout();
        Assert.Equal(-1, Current().MinimumX, 10);
        Assert.Equal(9, Current().MaximumX, 10);
        Assert.Equal(1, Current().MinimumY, 10);
        Assert.Equal(21, Current().MaximumY, 10);
        Assert.Equal(50, controller.Offset);
        surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(120, 65)) { Device = device });
        surface.Dispatch(new UiFocusLostInput());
        Assert.True(surface.TryFocus(element));
        surface.UpdateLayout();
        Assert.NotEqual(50, controller.Offset);
    }

    /// <summary>A constraint runs before storage, including when it returns the unchanged declaration.</summary>
    /// <param name="scatter">Whether to exercise a scatter chart.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConstraintKeepsOwnedRangeAtUnchangedDeclaration(bool scatter)
    {
        int notifications = 0;
        var navigation = new ChartNavigation(_ => _bounds, panAxes: ChartNavigationAxes.X, zoomAxes: ChartNavigationAxes.X);
        using UiSurface surface = Create(scatter, navigation, _ => notifications++);
        surface.Dispatch(new UiWheelInput(new(100, 50), new(0, 120)));
        Assert.Equal(_bounds, Range(surface));
        surface.Dispatch(new UiPointerInput(9, UiPointerPhase.Down, new(100, 50)));
        surface.Dispatch(new UiPointerInput(9, UiPointerPhase.Move, new(160, 50)));
        surface.Dispatch(new UiPointerInput(9, UiPointerPhase.Up, new(160, 50)));
        surface.UpdateLayout();
        Assert.Equal(_bounds, Range(surface));
        Assert.Equal(0, notifications);
    }

    private static IEnumerable<UiElement> Nodes(UiElement node)
    {
        yield return node;
        foreach (UiElement child in node.Children)
        {
            foreach (UiElement descendant in Nodes(child))
            {
                yield return descendant;
            }
        }
    }

    private static UiSurface Create(bool scatter, ChartNavigation? navigation, Action<ChartViewport>? changed = null)
    {
        Widget chart = scatter
            ? ScatterChart(viewport: _bounds, series: _series, navigation: navigation, onViewportChanged: changed)
            : LineChart(viewport: _bounds, series: _series, navigation: navigation, onViewportChanged: changed);
        var surface = new UiSurface(chart);
        surface.SetViewport(new(200, 100));
        surface.UpdateLayout();
        return surface;
    }

    private static ChartViewport Range(UiSurface surface) => (surface.RootElement is LineChartElement line ? line.Viewport : ((ScatterChartElement)surface.RootElement).Viewport)!;

    private sealed class Labels : ITextLayoutProvider
    {
        public TextLayout2D CreateLayout(string value, float maximumWidth, Lumyte.UI.Styling.TextStyle? style = null) => TextLayout2D.FromDrawings(value, new(0, 0, Math.Min(80, maximumWidth), 12), new(0, 0, Math.Min(80, maximumWidth), 12), 1, Array.Empty<TextDrawing2D>());
    }
}
