using Lumyte.Composition;
using Lumyte.UI.Media;

namespace Lumyte.UI.Charts;

/// <summary>Provides chart factories.</summary>
public static partial class Compose
{
    /// <summary>Contains chart declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>Displays series names and symbols, wrapping within the available width.</summary>
        [Composable]
        public partial class ChartLegend : Lumyte.UI.Compose.Definitions.Widget
        {
            private IReadOnlyList<ChartSeries> _series = Array.Empty<ChartSeries>();

            /// <summary>Initializes a new instance of the <see cref="ChartLegend"/> class.</summary>
            public ChartLegend()
            {
                ClipToBounds = true;
            }

            /// <summary>Gets or sets the series described by this legend.</summary>
            [ComposeParameter]
            public IReadOnlyList<ChartSeries> Series
            {
                get => _series;
                set => _series = Array.AsReadOnly((value ?? throw new ArgumentNullException(nameof(value))).ToArray());
            }

            /// <summary>Gets or sets the caller-owned label provider.</summary>
            [ComposeParameter]
            public ITextLayoutProvider? Labels { get; set; }

            /// <summary>Gets or sets a value indicating whether line symbols are shown.</summary>
            [ComposeParameter]
            public bool ShowLines { get; set; } = true;

            /// <summary>Gets or sets a value indicating whether point symbols are shown.</summary>
            [ComposeParameter]
            public bool ShowMarkers { get; set; } = true;

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new ChartLegendElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context)
            {
                ArgumentNullException.ThrowIfNull(Labels);
                foreach (ChartSeries series in Series)
                {
                    ArgumentNullException.ThrowIfNull(series);
                }
            }
        }
    }
}
