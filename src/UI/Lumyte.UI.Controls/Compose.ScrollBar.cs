using Lumyte.Composition;

namespace Lumyte.UI.Controls;

/// <summary>Provides passive control factories.</summary>
public static partial class Compose
{
    /// <summary>Contains control declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>A single control borrowing a viewport controller.</summary>
        [Composable(ExtensionsNamespace = "Lumyte.UI")]
        public partial class ScrollBar : Widget
        {
            /// <summary>Initializes a new instance of the <see cref="ScrollBar"/> class.</summary>
            public ScrollBar()
            {
                Role = UiRole.ScrollBar;
                Focusable = true;
            }

            /// <summary>Gets or sets optional theme-relative appearance overrides.</summary>
            [ComposeParameter]
            public ScrollBarStyle? Style { get; set; }

            /// <summary>Gets or sets the borrowed controller.</summary>
            [ComposeParameter]
            public ScrollController? Controller { get; set; }

            /// <summary>Gets or sets the control axis.</summary>
            [ComposeParameter]
            public UiOrientation Orientation { get; set; }

            /// <summary>Gets or sets the finite positive arrow increment.</summary>
            [ComposeParameter]
            public float LineStep { get; set; } = 20;

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new ScrollBarElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context)
            {
                ArgumentNullException.ThrowIfNull(Controller);
                ObjectDisposedException.ThrowIf(Controller.IsDisposed, Controller);

                if (!Enum.IsDefined(Orientation) || !float.IsFinite(LineStep) || LineStep <= 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(LineStep));
                }
            }
        }
    }
}
