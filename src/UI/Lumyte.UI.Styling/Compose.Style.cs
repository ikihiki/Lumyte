namespace Lumyte.UI.Styling;

/// <summary>Provides general, resource-free style scopes.</summary>
public static partial class Compose
{
    /// <summary>Begins a shared typography and component style scope.</summary>
    /// <param name="style">The immutable local overrides.</param>
    /// <returns>A no-node scope builder.</returns>
    public static StyleScope Style(UiStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        style.Validate();
        return new(style);
    }

    /// <summary>Applies general styling without a wrapper widget.</summary>
    /// <param name="style">The immutable overrides.</param>
    public readonly struct StyleScope(UiStyle style)
    {
        /// <summary>Annotates the subtree with local style values.</summary>
        /// <param name="content">The fresh subtree.</param>
        /// <returns>The same declaration.</returns>
        public Widget this[Widget content] => UiStyleContext.Provide(style, content);
    }
}
