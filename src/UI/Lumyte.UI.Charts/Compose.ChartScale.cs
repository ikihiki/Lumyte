using Lumyte.Composition;

namespace Lumyte.UI.Charts;

/// <summary>Provides chart factories.</summary>
public static partial class Compose
{
    /// <summary>Contains chart declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>Provides shared X/Y coordinates to overlaid plot children in declaration order.</summary>
        [Composable]
        public partial class ChartScale : Lumyte.UI.Compose.Definitions.Panel
        {
            /// <summary>Initializes a new instance of the <see cref="ChartScale"/> class.</summary>
            public ChartScale()
            {
                ClipToBounds = true;
            }

            /// <summary>Gets or sets optional outer axis ticks and labels.</summary>
            [ComposeParameter]
            public ChartAxes? Axes { get; set; }

            /// <summary>Gets or sets the shared visible range.</summary>
            [ComposeParameter]
            public ChartViewport Viewport { get; set; } = null!;

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new ChartScaleElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context)
            {
                ArgumentNullException.ThrowIfNull(Viewport);
                foreach (Lumyte.UI.Compose.Definitions.Widget child in context.GetChildren(this))
                {
                    if (child is LinePlot line)
                    {
                        foreach (ChartSeries series in line.Series)
                        {
                            _ = LineChartGeometry.Build(series, Viewport);
                        }
                    }

                    if (child is not LinePlot and not ScatterPlot)
                    {
                        throw new ArgumentException("ChartScale accepts plot children only.");
                    }
                }
            }
        }
    }
}
