using Lumyte.Composition;

namespace Lumyte.UI.Controls;

/// <summary>Provides generated typed control factories.</summary>
public static partial class Compose
{
    /// <summary>Contains passive control declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>A passive Switch declaration.</summary>
        [Composable(ExtensionsNamespace = "Lumyte.UI")]
        public partial class Switch : Widget
        {
            /// <summary>Initializes a new instance of the <see cref="Switch"/> class.</summary>
            public Switch()
            {
                Role = UiRole.Switch;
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
            public SwitchStyle? Style { get; set; }

            /// <summary>Gets or sets a value indicating whether the declared control is checked, without notification.</summary>
            [ComposeParameter]
            public bool IsOn { get; set; }

            /// <summary>Gets or sets the latest user-change callback.</summary>
            [ComposeParameter]
            public Action<bool>? OnChanged { get; set; }

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new SwitchElement(this);

            /// <inheritdoc/>
            protected override void ValidateDeclaration(UiWidgetValidationContext context)
            {
            }

            [ComposeSlot]
            private static void Background(Switch target, Widget[] children) => target.BackgroundChildren.Initialize(children);
        }
    }
}
