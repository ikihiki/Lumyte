using Lumyte.Composition;

namespace Lumyte.UI.Charts;

/// <summary>Provides generated chart factories.</summary>
public static partial class Compose
{
    /// <summary>Contains passive chart declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>A Cartesian line chart with optional axes, legend, point inspection and range navigation.</summary>
        [Composable]
        public partial class LineChart : Lumyte.UI.Compose.Definitions.Widget
        {
            private IReadOnlyList<ChartSeries> _series = Array.Empty<ChartSeries>();

            /// <summary>Initializes a new instance of the <see cref="LineChart"/> class.</summary>
            public LineChart()
            {
                ClipToBounds = true;
            }

            /// <summary>Gets or sets optional mouse/touch pan, wheel zoom and pinch settings.</summary>
            [ComposeParameter]
            public ChartNavigation? Navigation { get; set; }

            /// <summary>Gets or sets a callback after a user gesture changes the owned viewport.</summary>
            [ComposeParameter]
            public Action<ChartViewport>? OnViewportChanged { get; set; }

            /// <summary>Gets or sets optional hover and keyboard point inspection.</summary>
            [ComposeParameter]
            public ChartInspection? Inspection { get; set; }

            /// <summary>Gets or sets optional wrapped series legend settings.</summary>
            [ComposeParameter]
            public ChartLegendOptions? Legend { get; set; }

            /// <summary>Gets or sets optional outer axis ticks and labels; null preserves a plot-only body.</summary>
            [ComposeParameter]
            public ChartAxes? Axes { get; set; }

            /// <summary>Gets or sets explicit bounds, required at mounting.</summary>
            [ComposeParameter]
            public ChartViewport Viewport { get; set; } = null!;

            /// <summary>Gets or sets immutable series; the list is copied on assignment.</summary>
            [ComposeParameter]
            public IReadOnlyList<ChartSeries> Series
            {
                get => _series;
                set => _series = Array.AsReadOnly((value ?? throw new ArgumentNullException(nameof(value))).ToArray());
            }

            /// <summary>Gets or sets the positive finite line width in logical units.</summary>
            [ComposeParameter]
            public float StrokeWidth { get; set; } = 1;

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new LineChartElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context)
            {
                ArgumentNullException.ThrowIfNull(Viewport);
                if (!float.IsFinite(StrokeWidth) || StrokeWidth <= 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(StrokeWidth));
                }

                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (ChartSeries series in Series)
                {
                    ArgumentNullException.ThrowIfNull(series);
                    _ = LineChartGeometry.Build(series, Viewport);
                    if (!keys.Add(series.Key))
                    {
                        throw new ArgumentException("Series keys must be unique.", nameof(Series));
                    }
                }
            }
        }
    }
}
