using Lumyte.Composition;

namespace Lumyte.UI.Media;

/// <summary>Provides generated media factories.</summary>
public static partial class Compose
{
    /// <summary>Contains passive media configurations.</summary>
    public static partial class Definitions
    {
        /// <summary>Displays indeterminate progress driven only by the borrowed surface animation clock.</summary>
        [Composable(ExtensionsNamespace = "Lumyte.UI")]
        public partial class BusyIndicator : Lumyte.UI.Widget
        {
            /// <summary>Initializes a new instance of the <see cref="BusyIndicator"/> class.</summary>
            public BusyIndicator()
            {
                Role = UiRole.BusyIndicator;
            }

            /// <summary>Gets or sets optional theme-relative appearance overrides.</summary>
            [ComposeParameter]
            public BusyIndicatorStyle? Style { get; set; }

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new BusyIndicatorElement(this);
        }
    }
}
