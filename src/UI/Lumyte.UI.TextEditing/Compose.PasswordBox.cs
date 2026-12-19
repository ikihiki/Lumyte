using Lumyte.Composition;

namespace Lumyte.UI.TextEditing;

/// <summary>Provides editor factories.</summary>
public static partial class Compose
{
    /// <summary>Contains passive editor declarations.</summary>
    public static partial class Definitions
    {
        /// <summary>A controlled editor whose drawing and inspection conceal text.</summary>
        [Composable(ExtensionsNamespace = "Lumyte.UI")]
        public partial class PasswordBox : TextBox
        {
            /// <inheritdoc/>
            protected override UiElement CreateElement() => new PasswordBoxElement(this);

            [ComposeSlot]
            private static void Background(PasswordBox target, Lumyte.UI.Widget[] children) => target.BackgroundChildren.Initialize(children);
        }
    }
}
