using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Mathematics.Colors;
using Lumyte.UI;
using Lumyte.UI.Media;

namespace Lumyte.Documentation.Examples.Observatory;

/// <summary>Reusable sample widget for HTTP percentage bands and a finite instance-state timeline.</summary>
public sealed class ObservatoryPanels : Widget
{
    private readonly ShopScenario _source;
    private readonly ITextLayoutProvider _font;
    private readonly Func<double> _cursor;
    private readonly double _minimum;
    private readonly double _maximum;
    private readonly double _availableThrough;

    /// <summary>Initializes a new instance of the <see cref="ObservatoryPanels"/> class.</summary>
    /// <param name="source">Independent synthetic source.</param>
    /// <param name="font">Borrowed label provider.</param>
    /// <param name="minimum">First visible scenario second.</param>
    /// <param name="maximum">Last visible scenario second.</param>
    /// <param name="cursor">Reads the shared cursor second.</param>
    /// <param name="availableThrough">Latest reached second; future state cells remain empty.</param>
    public ObservatoryPanels(ShopScenario source, ITextLayoutProvider font, double minimum, double maximum, Func<double> cursor, double availableThrough = ShopScenario.Duration)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(cursor);
        if (!double.IsFinite(minimum) || !double.IsFinite(maximum) || minimum < 0 || maximum > ShopScenario.Duration || maximum <= minimum)
        {
            throw new ArgumentOutOfRangeException(nameof(maximum));
        }

        if (!double.IsFinite(availableThrough) || availableThrough < 0 || availableThrough > ShopScenario.Duration)
        {
            throw new ArgumentOutOfRangeException(nameof(availableThrough));
        }

        _availableThrough = availableThrough;
        _cursor = cursor;
        _source = source;
        _font = font;
        _minimum = minimum;
        _maximum = maximum;
        Width = 624;
        Height = 76;
        AutomationName = "HTTP status percentages and instance states";
    }

    /// <inheritdoc/>
    protected override UiElement CreateElement() => new Element(this);

    private sealed class Element(ObservatoryPanels widget) : UiElement<ObservatoryPanels>(widget)
    {
        private static readonly SRgba<float> _success = new(0.1f, 0.85f, 0.85f, 1);
        private static readonly SRgba<float> _warning = new(1, 0.7f, 0.2f, 1);
        private static readonly SRgba<float> _error = new(1, 0.35f, 0.4f, 1);
        private static readonly SRgba<float> _healthy = new(0.2f, 0.9f, 0.45f, 1);
        private static readonly SRgba<float> _absent = new(0.2f, 0.25f, 0.3f, 1);

        protected override UiInvalidation CompareConfiguration(ObservatoryPanels previous, ObservatoryPanels next) => UiInvalidation.Visual;

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints) => constraints.Constrain(new(624, 76));

        protected override void OnRecord(DrawingCanvas2D canvas)
        {
            canvas.FillRect(new(0, 0, 308, 76), new SRgba<float>(0.045f, 0.095f, 0.14f, 1));
            canvas.FillRect(new(316, 0, 308, 76), new SRgba<float>(0.045f, 0.095f, 0.14f, 1));
            canvas.DrawText(Widget._font.CreateLayout("HTTP % | 2xx / 4xx / 5xx", 300), new(6, 2));
            canvas.DrawText(Widget._font.CreateLayout("Instances 1-8 | healthy / slow / down / off", 300), new(322, 2));
            const int Columns = 120;
            int visibleColumns = (int)Math.Clamp(Math.Floor(Columns * (Widget._availableThrough - Widget._minimum) / (Widget._maximum - Widget._minimum)), 0, Columns);
            ShopSample[] points = Enumerable.Range(0, visibleColumns).Select(column => Widget._source.Sample((int)Math.Round(
                Widget._minimum + ((Widget._maximum - Widget._minimum) * (column + 0.5) / Columns)))).ToArray();
            for (int band = 0; band < 3 && points.Length > 0; band++)
            {
                var path = new PathBuilder2D();
                for (int column = 0; column < points.Length; column++)
                {
                    float lower = Boundary(points[column], band);
                    var left = new Vector2(6 + (column * 296f / Columns), 70 - (lower * 46));
                    if (column == 0)
                    {
                        path.MoveTo(left);
                    }
                    else
                    {
                        path.LineTo(left);
                    }

                    path.LineTo(new(6 + ((column + 1) * 296f / Columns), left.Y));
                }

                for (int column = points.Length - 1; column >= 0; column--)
                {
                    float upper = Boundary(points[column], band + 1);
                    float y = 70 - (upper * 46);
                    path.LineTo(new(6 + ((column + 1) * 296f / Columns), y));
                    path.LineTo(new(6 + (column * 296f / Columns), y));
                }

                path.Close();
                canvas.FillPath(path.Build(), band == 0 ? _success : band == 1 ? _warning : _error);
            }

            for (int row = 0; row < 8; row++)
            {
                int first = 0;
                while (first < points.Length)
                {
                    SRgba<float> color = State(points[first], row);
                    int last = first + 1;
                    while (last < points.Length && State(points[last], row) == color)
                    {
                        last++;
                    }

                    canvas.FillRect(new(348 + (first * 270f / Columns), 24 + (row * 6), (last - first) * 270f / Columns, 4), color);
                    first = last;
                }
            }

            double cursor = Widget._cursor();
            if (cursor >= Widget._minimum && cursor <= Widget._maximum && cursor <= Widget._availableThrough)
            {
                float position = (float)((cursor - Widget._minimum) / (Widget._maximum - Widget._minimum));
                canvas.DrawLine(new(6 + (position * 296), 24), new(6 + (position * 296), 70), _warning, new StrokeStyle2D { Width = 1 });
                canvas.DrawLine(new(348 + (position * 270), 24), new(348 + (position * 270), 72), _warning, new StrokeStyle2D { Width = 1 });
            }
        }

        private static float Boundary(ShopSample point, int band) => band switch
        {
            0 => 0,
            1 => (float)(1 - ((point.ClientErrors + point.ServerErrors) / point.Requests)),
            2 => (float)(1 - (point.ServerErrors / point.Requests)),
            _ => 1,
        };

        private static SRgba<float> State(ShopSample point, int row)
        {
            if (row >= point.Instances)
            {
                return _absent;
            }

            return row < 2 && point.Second is >= 470 and <= 510 ? _error : point.Degraded && row < 4 ? _warning : _healthy;
        }
    }
}
