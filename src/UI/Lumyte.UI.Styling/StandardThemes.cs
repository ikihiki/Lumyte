namespace Lumyte.UI.Styling;

/// <summary>Provides the default coordinated standard component themes.</summary>
public static class StandardThemes
{
    /// <summary>Gets the default light theme.</summary>
    public static UiTheme Light { get; } = StandardAppearance.Create(false);

    /// <summary>Gets the default dark theme.</summary>
    public static UiTheme Dark { get; } = StandardAppearance.Create(true);
}
