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
    private readonly float _width;
    private readonly bool _narrow;
    private readonly double _availableThrough;

    /// <summary>Initializes a new instance of the <see cref="ObservatoryPanels"/> class.</summary>
    /// <param name="source">Independent synthetic source.</param>
    /// <param name="font">Borrowed label provider.</param>
    /// <param name="minimum">First visible scenario second.</param>
    /// <param name="maximum">Last visible scenario second.</param>
    /// <param name="cursor">Reads the shared cursor second.</param>
    /// <param name="width">Available logical width.</param>
    /// <param name="narrow">Stacks the two panels vertically.</param>
    /// <param name="availableThrough">Latest observed scenario second; future cells remain empty.</param>
    public ObservatoryPanels(ShopScenario source, ITextLayoutProvider font, double minimum, double maximum, Func<double> cursor, float width = 624, bool narrow = false, double availableThrough = ShopScenario.Duration)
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
        _width = width;
        _narrow = narrow;
        Width = width;
        Height = narrow ? 158 : 76;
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

        protected override Vector2 LayoutOverride(UiBoxConstraints constraints) => constraints.Constrain(new(Widget._width, Widget._narrow ? 158 : 76));

        protected override void OnRecord(DrawingCanvas2D canvas)
        {
            float panelWidth = Widget._narrow ? Widget._width : (Widget._width - 8) / 2;
            float secondX = Widget._narrow ? 0 : panelWidth + 8;
            float secondY = Widget._narrow ? 82 : 0;
            float bandWidth = panelWidth - 12;
            float stateWidth = panelWidth - 38;
            float stateX = secondX + 32;
            canvas.FillRect(new(0, 0, panelWidth, 76), new SRgba<float>(0.045f, 0.095f, 0.14f, 1));
            canvas.FillRect(new(secondX, secondY, panelWidth, 76), new SRgba<float>(0.045f, 0.095f, 0.14f, 1));
            canvas.DrawText(Widget._font.CreateLayout("HTTP % | 2xx / 4xx / 5xx", bandWidth), new(6, 2));
            canvas.DrawText(Widget._font.CreateLayout("Instances 1-8 | healthy / slow / down / off", bandWidth), new(secondX + 6, secondY + 2));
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
                    var left = new Vector2(6 + (column * bandWidth / Columns), 70 - (lower * 46));
                    if (column == 0)
                    {
                        path.MoveTo(left);
                    }
                    else
                    {
                        path.LineTo(left);
                    }

                    path.LineTo(new(6 + ((column + 1) * bandWidth / Columns), left.Y));
                }

                for (int column = points.Length - 1; column >= 0; column--)
                {
                    float upper = Boundary(points[column], band + 1);
                    float y = 70 - (upper * 46);
                    path.LineTo(new(6 + ((column + 1) * bandWidth / Columns), y));
                    path.LineTo(new(6 + (column * bandWidth / Columns), y));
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

                    canvas.FillRect(new(stateX + (first * stateWidth / Columns), secondY + 24 + (row * 6), (last - first) * stateWidth / Columns, 4), color);
                    first = last;
                }
            }

            double cursor = Widget._cursor();
            if (cursor >= Widget._minimum && cursor <= Widget._maximum && cursor <= Widget._availableThrough)
            {
                float position = (float)((cursor - Widget._minimum) / (Widget._maximum - Widget._minimum));
                canvas.DrawLine(new(6 + (position * bandWidth), 24), new(6 + (position * bandWidth), 70), _warning, new StrokeStyle2D { Width = 1 });
                canvas.DrawLine(new(stateX + (position * stateWidth), secondY + 24), new(stateX + (position * stateWidth), secondY + 72), _warning, new StrokeStyle2D { Width = 1 });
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
