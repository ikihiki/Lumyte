namespace Lumyte.UI.Styling;

/// <summary>Provides the previous standard theme snapshots for explicit compatibility.</summary>
public static class LegacyThemes
{
    /// <summary>Gets the light theme.</summary>
    public static UiTheme Light { get; } = new(new(
        new(0.98f, 0.98f, 0.99f, 1),
        new(0.1f, 0.1f, 0.12f, 1),
        new(0.18f, 0.35f, 0.75f, 1),
        new(1, 1, 1, 1),
        new(0.5f, 0.5f, 0.55f, 1),
        new(0.85f, 0.85f, 0.87f, 1),
        new(0.45f, 0.45f, 0.48f, 1)));

    /// <summary>Gets the dark theme.</summary>
    public static UiTheme Dark { get; } = new(new(
        new(0.09f, 0.09f, 0.11f, 1),
        new(0.95f, 0.95f, 0.97f, 1),
        new(0.4f, 0.35f, 0.95f, 1),
        new(1, 1, 1, 1),
        new(0.6f, 0.6f, 0.65f, 1),
        new(0.22f, 0.22f, 0.25f, 1),
        new(0.55f, 0.55f, 0.6f, 1)));
}
