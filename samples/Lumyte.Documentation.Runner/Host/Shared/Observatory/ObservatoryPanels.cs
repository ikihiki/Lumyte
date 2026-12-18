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

    /// <summary>Initializes a new instance of the <see cref="ObservatoryPanels"/> class.</summary>
    /// <param name="source">Independent synthetic source.</param>
    /// <param name="font">Borrowed label provider.</param>
    /// <param name="minimum">First visible scenario second.</param>
    /// <param name="maximum">Last visible scenario second.</param>
    /// <param name="cursor">Reads the shared cursor second.</param>
    public ObservatoryPanels(ShopScenario source, ITextLayoutProvider font, double minimum, double maximum, Func<double> cursor)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(cursor);
        if (!double.IsFinite(minimum) || !double.IsFinite(maximum) || minimum < 0 || maximum > ShopScenario.Duration || maximum <= minimum)
        {
            throw new ArgumentOutOfRangeException(nameof(maximum));
        }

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
            for (int column = 0; column < Columns; column++)
            {
                double start = Widget._minimum + ((Widget._maximum - Widget._minimum) * column / Columns);
                double end = Widget._minimum + ((Widget._maximum - Widget._minimum) * (column + 1) / Columns);
                ShopSample point = Widget._source.Sample((int)Math.Round((start + end) / 2));
                float client = (float)(point.ClientErrors / point.Requests);
                float server = (float)(point.ServerErrors / point.Requests);
                float success = 1 - client - server;
                float x = 6 + (column * 296f / Columns);
                float width = 296f / Columns;
                canvas.FillRect(new(x, 24 + ((1 - success) * 46), width, success * 46), _success);
                canvas.FillRect(new(x, 24 + (server * 46), width, client * 46), _warning);
                canvas.FillRect(new(x, 24, width, server * 46), _error);
                for (int row = 0; row < 8; row++)
                {
                    SRgba<float> state = row >= point.Instances ? _absent : point.Degraded && row < 4 ? _warning : _healthy;
                    if (row < 2 && point.Second is >= 470 and <= 510)
                    {
                        state = _error;
                    }

                    canvas.FillRect(new(348 + (column * 270f / Columns), 24 + (row * 6), 270f / Columns, 4), state);
                }
            }

            double cursor = Widget._cursor();
            if (cursor >= Widget._minimum && cursor <= Widget._maximum)
            {
                float position = (float)((cursor - Widget._minimum) / (Widget._maximum - Widget._minimum));
                canvas.DrawLine(new(6 + (position * 296), 24), new(6 + (position * 296), 70), _warning, new StrokeStyle2D { Width = 1 });
                canvas.DrawLine(new(348 + (position * 270), 24), new(348 + (position * 270), 72), _warning, new StrokeStyle2D { Width = 1 });
            }
        }
    }
}
