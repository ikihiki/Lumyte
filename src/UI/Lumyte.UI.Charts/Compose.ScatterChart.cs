using Lumyte.Composition;

namespace Lumyte.UI.Charts;

/// <summary>Provides generated chart factories.</summary>
public static partial class Compose
{
    /// <summary>Contains passive chart declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>A read-only Cartesian X/Y scatter plot; labels and controls compose outside its body.</summary>
        [Composable]
        public partial class ScatterChart : Lumyte.UI.Compose.Definitions.Widget
        {
            private IReadOnlyList<ChartSeries> _series = Array.Empty<ChartSeries>();

            /// <summary>Initializes a new instance of the <see cref="ScatterChart"/> class.</summary>
            public ScatterChart()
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

            /// <summary>Gets or sets the positive finite marker diameter in logical units.</summary>
            [ComposeParameter]
            public float MarkerSize { get; set; } = 6;

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new ScatterChartElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context)
            {
                ArgumentNullException.ThrowIfNull(Viewport);
                if (!float.IsFinite(MarkerSize) || MarkerSize <= 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(MarkerSize));
                }

                var keys = new HashSet<string>(StringComparer.Ordinal);
                foreach (ChartSeries series in Series)
                {
                    ArgumentNullException.ThrowIfNull(series);

                    if (!keys.Add(series.Key))
                    {
                        throw new ArgumentException("Series keys must be unique.", nameof(Series));
                    }
                }
            }
        }
    }
}
