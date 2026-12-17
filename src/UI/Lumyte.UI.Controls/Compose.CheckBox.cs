using Lumyte.Composition;

namespace Lumyte.UI.Controls;

/// <summary>Provides generated typed control factories.</summary>
public static partial class Compose
{
    /// <summary>Contains passive control declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>A passive CheckBox declaration.</summary>
        [Composable(ExtensionsNamespace = "Lumyte.UI")]
        public partial class CheckBox : Widget
        {
            /// <summary>Initializes a new instance of the <see cref="CheckBox"/> class.</summary>
            public CheckBox()
            {
                Role = UiRole.CheckBox;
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
            public CheckBoxStyle? Style { get; set; }

            /// <summary>Gets or sets a value indicating whether the declared control is checked, without notification.</summary>
            [ComposeParameter]
            public bool? IsChecked { get; set; } = false;

            /// <summary>Gets or sets the latest user-change callback.</summary>
            [ComposeParameter]
            public Action<bool?>? OnChanged { get; set; }

            /// <summary>Gets or sets a value indicating whether user activation cycles through mixed.</summary>
            [ComposeParameter]
            public bool ThreeState { get; set; }

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new CheckBoxElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context)
            {
            }

            [ComposeSlot]
            private static void Background(CheckBox target, Widget[] children) => target.BackgroundChildren.Initialize(children);
        }
    }
}
