namespace Lumyte.UI.TextEditing;

/// <summary>Provides text service scopes.</summary>
public static partial class Compose
{
    /// <summary>Provides a borrowed text service to a subtree without adding a visual node.</summary>
    /// <param name="font">The caller-owned text service.</param>
    /// <returns>The scope builder.</returns>
    public static EditorFontScope EditorFont(IUiTextLayoutProvider font) => new(font);

    /// <summary>Applies an inherited text service.</summary>
    /// <param name="font">The caller-owned text service.</param>
    public readonly struct EditorFontScope(IUiTextLayoutProvider font)
    {
        /// <summary>Annotates the subtree with a font service.</summary>
        /// <param name="content">The fresh subtree.</param>
        /// <returns>The same declaration.</returns>
        public Widget this[Widget content] => UiEditorTextContext.Provide(font, content);
    }
}
