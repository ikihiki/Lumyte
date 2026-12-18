namespace Lumyte.UI.TextEditing;

/// <summary>Provides borrowed text services to a subtree without adding a visual element.</summary>
public static class UiEditorTextContext
{
    /// <summary>Gets the inherited text service identity.</summary>
    public static UiContextKey<IUiTextLayoutProvider?> Font { get; } = new();

    /// <summary>Provides a borrowed font service for this declaration and its descendants.</summary>
    /// <typeparam name="T">The declaration type.</typeparam>
    /// <param name="font">The caller-owned text service.</param>
    /// <param name="content">The subtree receiving the service.</param>
    /// <returns>The same declaration with its scoped service.</returns>
    public static T Provide<T>(IUiTextLayoutProvider font, T content)
        where T : Widget
    {
        ArgumentNullException.ThrowIfNull(font);
        CoreCompose.Provide(Font, font, content);
        return content;
    }
}
