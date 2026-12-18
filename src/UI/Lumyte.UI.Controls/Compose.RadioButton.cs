using Lumyte.Composition;

namespace Lumyte.UI.Controls;

/// <summary>Provides generated typed control factories.</summary>
public static partial class Compose
{
    /// <summary>Contains passive control declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>A passive RadioButton declaration.</summary>
        [Composable(ExtensionsNamespace = "Lumyte.UI")]
        public partial class RadioButton : Widget
        {
            /// <summary>Initializes a new instance of the <see cref="RadioButton"/> class.</summary>
            public RadioButton()
            {
                Role = UiRole.RadioButton;
                Focusable = true;
                Children = CreateChildren(1);
                BackgroundChildren = CreateChildren();
            }

            /// <summary>Gets ordinary content, initialized once.</summary>
            [ComposeContent]
            public WidgetChildren Children { get; }

            /// <summary>Gets the optional background slot.</summary>
            public WidgetChildren BackgroundChildren { get; }

            /// <summary>Gets or sets optional theme-relative appearance overrides.</summary>
            [ComposeParameter]
            public RadioButtonStyle? Style { get; set; }

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new RadioButtonElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context)
            {
                if (string.IsNullOrEmpty(Key) || context.GetParent(this) is not RadioGroup)
                {
                    throw new InvalidOperationException("RadioButton requires a nonempty inherited Key and direct RadioGroup parent.");
                }
            }

            [ComposeSlot]
            private static void Background(RadioButton target, Widget[] children) => target.BackgroundChildren.Initialize(children);
        }
    }
}
