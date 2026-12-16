using Lumyte.Composition;

namespace Lumyte.UI.Charts;

/// <summary>Provides generated chart factories.</summary>
public static partial class Compose
{
    /// <summary>Contains passive chart declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>A read-only Cartesian X/Y line plot; labels and controls compose outside its body.</summary>
        [Composable]
        public partial class LinePlot : Lumyte.UI.Compose.Definitions.Widget
        {
            private IReadOnlyList<ChartSeries> _series = Array.Empty<ChartSeries>();

            /// <summary>Initializes a new instance of the <see cref="LinePlot"/> class.</summary>
            public LinePlot()
            {
                ClipToBounds = true;
            }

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
            protected override UiElement CreateElement() => new LinePlotElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context)
            {
                if (!float.IsFinite(StrokeWidth) || StrokeWidth <= 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(StrokeWidth));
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

                if (context.GetParent(this) is not Definitions.ChartScale)
                {
                    throw new ArgumentException("LinePlot requires a ChartScale parent.");
                }

                if (context.GetChildren(this).Count != 0)
                {
                    throw new ArgumentException("A chart is a drawing leaf.");
                }
            }
        }
    }
}
