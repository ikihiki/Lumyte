using Lumyte.Composition;

namespace Lumyte.UI.TextEditing;

/// <summary>Provides editor factories.</summary>
public static partial class Compose
{
    /// <summary>Contains passive editor declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>A controlled multiline editor with optional wrapping.</summary>
        [Composable(ExtensionsNamespace = "Lumyte.UI")]
        public partial class TextArea : TextBox
        {
            /// <summary>Gets or sets a value indicating whether lines wrap at the viewport width.</summary>
            [ComposeParameter]
            public bool WrapText { get; set; } = true;

            /// <inheritdoc/>
            protected override UiElement CreateElement() => new TextAreaElement(this);

            [ComposeSlot]
            private static void Background(TextArea target, Lumyte.UI.Widget[] children) => target.BackgroundChildren.Initialize(children);
        }
    }
}
