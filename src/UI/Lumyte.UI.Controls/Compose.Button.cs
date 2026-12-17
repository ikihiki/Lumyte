using Lumyte.Composition;

namespace Lumyte.UI.Controls;

/// <summary>Provides generated static factories for passive UI declarations.</summary>
public static partial class Compose
{
    /// <summary>Contains widget definitions and generated construction members.</summary>
    public static partial class Definitions
    {
        /// <summary>A container with one content child and an ordered background slot.</summary>
        [Composable(ExtensionsNamespace = "Lumyte.UI")]
        public partial class Button : Lumyte.UI.Widget
        {
            /// <summary>Initializes a new instance of the <see cref="Button"/> class.</summary>
            public Button()
            {
                Role = UiRole.Button;
                Focusable = true;
                Children = CreateChildren(1);
                BackgroundChildren = CreateChildren();
            }

            /// <summary>Gets the zero or one ordinary child, initialized at most once.</summary>
            [ComposeContent]
            public WidgetChildren Children { get; }

            /// <summary>Gets an immutable snapshot of the children owned by the background slot.</summary>
            public WidgetChildren BackgroundChildren { get; }

            /// <summary>Gets or sets the standard visual treatment.</summary>
            [ComposeParameter]
            public ButtonVariant Variant { get; set; }

            /// <summary>Gets or sets the standard size category.</summary>
            [ComposeParameter]
            public ControlSize Size { get; set; } = ControlSize.Auto;

            /// <summary>Gets or sets this button's explicit appearance; null uses scoped defaults.</summary>
            [ComposeParameter]
            public ButtonStyle? Style { get; set; }

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new ButtonElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context)
            {
                if (!Enum.IsDefined(Variant) || !Enum.IsDefined(Size))
                {
                    throw new ArgumentOutOfRangeException(nameof(Variant));
                }
            }

            [ComposeSlot]
            private static void Background(Button target, Widget[] children) =>
                target.BackgroundChildren.Initialize(children);
        }
    }
}
