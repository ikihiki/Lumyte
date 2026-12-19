using System.Globalization;
using System.Numerics;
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
public sealed class ObservatoryDashboard : IDisposable
{
    private static readonly SRgba<float> _cyan = new(0.1f, 0.85f, 0.95f, 1);
    private static readonly SRgba<float> _amber = new(1, 0.7f, 0.2f, 1);
    private static readonly SRgba<float> _coral = new(1, 0.35f, 0.4f, 1);
    private readonly ParleyTextEngine2D _engine = new();
    private readonly ShopScenario _source = new();
    private readonly ITextLayoutProvider _font;
    private readonly UiSurface _surface;
    private readonly ReplayClock _clock = new();
    private readonly ShopReplayData _data = new();
    private readonly bool _streaming;
    private bool _disposed;
    private int _lastSecond = 480;
    private int _revision;
    private bool _dirty;

    /// <summary>Initializes a new instance of the <see cref="ObservatoryDashboard"/> class.</summary>
    /// <param name="streaming">Displays only observations reached by the scenario clock.</param>
    public ObservatoryDashboard(bool streaming = false)
    {
        try
        {
            _font = UiPreview.CreateLabelFont(_engine);
            _streaming = streaming;
            if (streaming)
            {
                _clock.Seek(0);
                _clock.Toggle();
                _lastSecond = 0;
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
    /// <param name="streaming">Starts at zero with progressively generated observations.</param>
    public static DrawingExample2D Create(bool streaming = false)
    {
        var dashboard = new ObservatoryDashboard(streaming);
        return new DrawingExample2D(
            record: canvas =>
            {
                if (dashboard._dirty)
                {
                    dashboard._surface.Rebuild(dashboard.Build());
                    dashboard._dirty = false;
                }

                dashboard._surface.UpdateLayout();
                canvas.Save();
                canvas.Scale(new Vector2(0.5f));
                dashboard._surface.Record(canvas);
                canvas.Restore();
            },
            snapshot: () => new(new((float)dashboard._clock.Position, 900), _cyan, dashboard._revision),
            caption: () => string.Create(CultureInfo.InvariantCulture, $"DEMO DATA | Replay={dashboard._clock.Position:F2}s | Samples={dashboard._data.Samples.Count}"),
            dispose: dashboard.Dispose,
            click: dashboard._clock.Toggle,
            advance: (_, seconds) => dashboard.Advance(seconds),
            playing: () => dashboard._clock.Playing).WithMaximumTimeStep(5);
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

    private void Advance(float seconds)
    {
        _clock.Advance(seconds);
        if ((int)_clock.Position != _lastSecond)
        {
            _lastSecond = (int)_clock.Position;
            _dirty = true;
            _revision++;
        }
    }

    private Widget Build()
    {
        _data.Update(_streaming ? Math.Floor(_clock.Position) : ShopScenario.Duration);
        ShopSample current = _source.Sample((int)_clock.Position);
        IReadOnlyList<ShopSample> points = _data.Samples;
        ChartSeries Series(string key, string title, Func<ShopSample, double> value, SRgba<float> color) =>
            new(key, title, points.Select(point => new ChartPoint(point.Second, value(point))), color, virtualize: true);
        ChartSeries traffic = Series("traffic", "req/s", point => point.Requests, _cyan);
        ChartSeries p50 = Series("p50", "p50", point => point.P50, _cyan);
        ChartSeries p95 = Series("p95", "p95", point => point.P95, _amber);
        ChartSeries p99 = Series("p99", "p99", point => point.P99, _coral);
        Widget Chart(string title, double maximum, ChartSeries[] series)
        {
            Widget plot = Lumyte.UI.Charts.Compose.LineChart(
                viewport: new ChartViewport(0, 900, 0, maximum),
                series: series,
                axes: new ChartAxes(_font, intervals: 3, formatX: value => Time(value)),
                legend: new ChartLegendOptions(_font),
                width: 296,
                height: 118);
            Widget body = Stack(spacing: 3)[Text(value: title), plot];
            return Card(308, 150, body);
        }

        Widget stats = Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
            Stat("Requests / sec", current.Requests.ToString("F0", CultureInfo.InvariantCulture)),
            Stat("Error rate", (100 * current.ServerErrors / current.Requests).ToString("F1", CultureInfo.InvariantCulture) + "%"),
            Stat("Latency p95", current.P95.ToString("F0", CultureInfo.InvariantCulture) + " ms"),
            Stat("Instances", current.Instances.ToString(CultureInfo.InvariantCulture))];
        Widget charts = Stack(orientation: UiOrientation.Horizontal, spacing: 8)[
            Chart("Request traffic", 1600, [traffic]),
            Chart("Response latency (ms)", 1600, [p50, p95, p99])];
        ShopEvent[] events = _source.Events.Where(item => item.Second <= current.Second).ToArray();
        Widget list = Lumyte.UI.Collections.Compose.ListBox<ShopEvent>(
            items: events,
            keySelector: item => item.Second.ToString(CultureInfo.InvariantCulture),
            itemTemplate: item => Text(value: $"{Time(item.Second)}  {item.Severity}  {item.Service}  {item.Message}"),
            virtualization: new UiItemVirtualization(20, 1),
            width: 612,
            height: 72,
            automationName: "Scenario event log");
        Widget log = Stack(spacing: 4)[Text(value: "Event log | time / severity / service / message"), list];
        Widget content = Stack(spacing: 8, with: [Padding.All(8)])[
            Text(value: "Lumyte Observatory | Shop operations | DEMO"),
            stats,
            charts,
            Card(624, 104, log)];
        Widget root = Panel(width: 640, height: 360)[
            Rectangle(fill: new SRgba<float>(0.025f, 0.055f, 0.09f, 1)), content];
        return UiTextContext.Provide(_font, root);
    }
}
