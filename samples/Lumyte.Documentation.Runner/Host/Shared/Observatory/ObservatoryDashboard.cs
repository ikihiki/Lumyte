using System.Globalization;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Charts;
using Lumyte.UI.Collections;
using Lumyte.UI.Media;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Media.Compose;

namespace Lumyte.Documentation.Examples.Observatory;

/// <summary>An offline monitoring sample built with real charts and a virtualized event list.</summary>
public sealed partial class ObservatoryDashboard : IDisposable
{
    private static readonly SRgba<float> _cyan = new(0.1f, 0.85f, 0.95f, 1);
    private static readonly SRgba<float> _amber = new(1, 0.7f, 0.2f, 1);
    private static readonly SRgba<float> _coral = new(1, 0.35f, 0.4f, 1);
    private readonly ParleyTextEngine2D _engine = new();
    private readonly ShopScenario _source = new();
    private readonly ITextLayoutProvider _font;
    private readonly ITextLayoutProvider _chartFont;
    private readonly UiSurface _surface;
    private readonly ReplayClock _clock = new();
    private readonly bool _streaming;
    private readonly ShopReplayData _data = new();
    private ChartSeries[] _series = [];
    private int _seriesCount = -1;
    private double _minimum;
    private double _maximum = ShopScenario.Duration;
    private double _cursor = 480;
    private int _revision;
    private int _lastSecond = 480;
    private bool _dirty;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="ObservatoryDashboard"/> class.</summary>
    /// <param name="streaming">Displays only observations reached by the scenario clock.</param>
    public ObservatoryDashboard(bool streaming = false)
    {
        try
        {
            _font = UiPreview.CreateLabelFont(_engine);
            _chartFont = new ChartLabels(_font);
            _streaming = streaming;
            if (streaming)
            {
                _clock.Seek(0);
                _clock.Toggle();
                _lastSecond = 0;
                _cursor = 0;
            }

            _surface = new UiSurface(Build());
            _surface.SetViewport(new(640, 360));
            _surface.UpdateLayout();
        }
        catch
        {
            _engine.Dispose();
            throw;
        }
    }

    /// <summary>Creates an isolated drawing example owned by the documentation host.</summary>
    /// <returns>A disposable executable example.</returns>
    /// <param name="streaming">Starts at zero and consumes progressively generated observations.</param>
    public static DrawingExample2D Create(bool streaming = false)
    {
        var dashboard = new ObservatoryDashboard(streaming);
        return new DrawingExample2D(
            record: dashboard.Record,
            snapshot: () => new(new((float)dashboard._clock.Position, (float)(dashboard._maximum - dashboard._minimum)), _cyan, dashboard._revision),
            pointerMove: point => dashboard.MoveCursor(point * 2),
            click: () =>
            {
                if (dashboard._clock.Position >= ShopScenario.Duration)
                {
                    dashboard.Seek(0);
                }

                dashboard._clock.Toggle();
                dashboard._dirty = true;
            },
            dispose: dashboard.Dispose,
            advance: (_, seconds) => dashboard.Advance(seconds),
            playing: () => dashboard._clock.Playing,
            caption: dashboard.Describe,
            timeline: new DrawingTimeline(ShopScenario.Duration, () => dashboard._clock.Position, dashboard.Seek, dashboard._clock.SetSpeed)
            {
                OptionLabel = "Focus 3 min / full range",
                SetOption = focus => dashboard.SetRange(focus ? dashboard._clock.Position - 90 : 0, focus ? dashboard._clock.Position + 90 : 900),
            }).WithInput(dashboard.Input, captureNavigation: true).WithMaximumTimeStep(5);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _surface.Dispose();
            _engine.Dispose();
        }
    }

    private static Widget Stat(string title, string value) => Card(150, 48, Stack(spacing: 2)[Text(value: title), Text(value: value)]);

    private static Widget Card(float width, float height, Widget content) => Panel(width: width, height: height)[
        Rectangle(fill: new SRgba<float>(0.045f, 0.095f, 0.14f, 1)),
        Stack(with: [Padding.All(6)])[content]];

    private static string Time(double seconds) => string.Create(CultureInfo.InvariantCulture, $"{(int)seconds / 60:00}:{(int)seconds % 60:00}");

    private Widget Build()
    {
        _data.Update(_streaming ? Math.Floor(_clock.Position) : ShopScenario.Duration);
        if (_seriesCount != _data.Samples.Count)
        {
            ChartSeries Series(string key, Func<ShopSample, double> value, SRgba<float> color) =>
                new(key, key, _data.Samples.Select(point => new ChartPoint(point.Second, value(point))), color, virtualize: true);
            _series = [Series("req/s", point => point.Requests, _cyan), Series("p50", point => point.P50, _cyan), Series("p95", point => point.P95, _amber), Series("p99", point => point.P99, _coral)];
            _seriesCount = _data.Samples.Count;
        }

        ShopSample current = _source.Sample((int)_clock.Position);
        Widget Chart(string title, double maximum, ChartSeries[] series)
        {
            Widget plot = Lumyte.UI.Charts.Compose.LineChart(
                viewport: new ChartViewport(_minimum, _maximum, 0, maximum),
                series: series,
                navigation: new ChartNavigation(panAxes: ChartNavigationAxes.X, zoomAxes: ChartNavigationAxes.X, constrainViewport: ConstrainRange),
                onViewportChanged: range => SetRange(range.MinimumX, range.MaximumX),
                axes: new ChartAxes(_chartFont, intervals: 3, formatX: value => Time(value), formatY: value => value.ToString("0", CultureInfo.InvariantCulture), automaticTicks: false),
                legend: new ChartLegendOptions(_chartFont),
                width: 296,
                height: 68);
            Widget body = Stack(spacing: 3)[Text(value: title), plot];
            return Card(308, 100, body);
        }

        Widget stats = Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
            Stat("Requests / sec", current.Requests.ToString("F0", CultureInfo.InvariantCulture)),
            Stat("Error rate", (100 * current.ServerErrors / current.Requests).ToString("F1", CultureInfo.InvariantCulture) + "%"),
            Stat("Latency p95", current.P95.ToString("F0", CultureInfo.InvariantCulture) + " ms"),
            Stat("Instances", current.Instances.ToString(CultureInfo.InvariantCulture))];
        Widget charts = Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
            Chart("Request traffic", 1600, [_series[0]]),
            Chart("Response latency (ms)", 1600, [_series[1], _series[2], _series[3]])];
        ShopEvent[] events = _source.Events.Concat(Enumerable.Range(0, (current.Second / 10) + 1)
            .Select(index => new ShopEvent(index * 10, "INFO", "metrics", "Synthetic health sample")))
            .Where(item => item.Second >= _minimum && item.Second <= Math.Min(current.Second, _maximum))
            .OrderByDescending(item => item.Second).ThenBy(item => item.Service, StringComparer.Ordinal).ToArray();
        Widget list = Lumyte.UI.Collections.Compose.ListBox<ShopEvent>(
            items: events,
            key: _streaming ? "stream-log-" + current.Second.ToString(CultureInfo.InvariantCulture) : null,
            keySelector: item => item.Second.ToString(CultureInfo.InvariantCulture) + item.Service,
            itemTemplate: item => Text(value: $"{Time(item.Second)}  {item.Severity}  {item.Service}  {item.Message}"),
            virtualization: new UiItemVirtualization(20, 1),
            width: 612,
            height: 44,
            automationName: "Scenario event log");
        Widget log = Stack(spacing: 4)[Text(value: "Event log | time / severity / service / message"), list];
        Widget content = Stack(spacing: 6, with: [Padding.All(8)])[
            Text(value: "Lumyte Observatory | Shop operations | DEMO"),
            stats,
            charts,
            new ObservatoryPanels(_source, _font, _minimum, _maximum, () => _cursor, _streaming ? Math.Floor(_clock.Position) : ShopScenario.Duration),
            Card(624, 76, log)];
        Widget root = Panel(width: 640, height: 360)[
            Rectangle(fill: new SRgba<float>(0.025f, 0.055f, 0.09f, 1)), content];
        return UiTextContext.Provide(_font, root);
    }

    private sealed class ChartLabels(ITextLayoutProvider font) : ITextLayoutProvider
    {
        /// <inheritdoc/>
        public TextLayout2D CreateLayout(string value, float maximumWidth, Lumyte.UI.Styling.TextStyle? style = null) =>
            font.CreateLayout(value, maximumWidth, (style ?? new()) with { FontSize = 10, LineHeight = 1 });
    }
}
