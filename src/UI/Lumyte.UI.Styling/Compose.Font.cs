namespace Lumyte.UI.Styling;

/// <summary>Provides resource-free typography scopes.</summary>
public static partial class Compose
{
    /// <summary>Begins a typography override, never a service or font-resource scope.</summary>
    /// <param name="style">The local immutable typography values.</param>
    /// <returns>A no-node scope builder.</returns>
    public static FontScope Font(TextStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        style.Validate();
        return new(style);
    }

    /// <summary>Applies typography without a wrapper widget.</summary>
    /// <param name="style">The immutable overrides.</param>
    public readonly struct FontScope(TextStyle style)
    {
        /// <summary>Annotates the subtree with local typography.</summary>
        /// <param name="content">The fresh subtree.</param>
        /// <returns>The same declaration.</returns>
        public Widget this[Widget content] => CoreCompose.Provide(UiTypographyContext.Style, style, content);
    }
}
