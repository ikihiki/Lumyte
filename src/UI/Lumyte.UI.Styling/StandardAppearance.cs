using Lumyte.Mathematics.Colors;

namespace Lumyte.UI.Styling;

/// <summary>Shared tokens and palettes for default standard component appearances.</summary>
public static class StandardAppearance
{
    /// <summary>Gets the shared control radius token, overridable in a theme or local style.</summary>
    public static ThemeToken<float> Radius { get; } = new("Modern.Radius");

    /// <summary>Gets the horizontal editor inset token.</summary>
    public static ThemeToken<float> InputHorizontalPadding { get; } = new("Modern.InputHorizontalPadding");

    /// <summary>Gets the vertical editor inset token.</summary>
    public static ThemeToken<float> InputVerticalPadding { get; } = new("Modern.InputVerticalPadding");

    /// <summary>Gets the shared selection mark size token.</summary>
    public static ThemeToken<float> MarkSize { get; } = new("Modern.MarkSize");

    /// <summary>Gets the switch track width token.</summary>
    public static ThemeToken<float> SwitchSize { get; } = new("Modern.SwitchSize");

    /// <summary>Gets the shared label gap token.</summary>
    public static ThemeToken<float> Gap { get; } = new("Modern.Gap");

    /// <summary>Gets the raised neutral surface token.</summary>
    public static ThemeToken<SRgba<float>> Raised { get; } = new("Modern.Raised");

    /// <summary>Gets the neutral hover surface token.</summary>
    public static ThemeToken<SRgba<float>> Hover { get; } = new("Modern.Hover");

    /// <summary>Gets the accent hover token.</summary>
    public static ThemeToken<SRgba<float>> AccentHover { get; } = new("Modern.AccentHover");

    /// <summary>Gets the accent pressed token.</summary>
    public static ThemeToken<SRgba<float>> AccentPressed { get; } = new("Modern.AccentPressed");

    /// <summary>Gets the soft selection surface token.</summary>
    public static ThemeToken<SRgba<float>> Selection { get; } = new("Modern.Selection");

    internal static ThemeToken<bool> Enabled { get; } = new("StandardAppearance.Enabled");

    /// <summary>Creates a standard component palette.</summary>
    /// <param name="dark">Whether to use the dark palette.</param>
    /// <returns>The immutable palette and shared tokens.</returns>
    public static UiTheme Create(bool dark)
    {
        UiTheme theme = new(new ThemeColors(
            dark ? Color(0x111b21) : Color(0xf6f8fa),
            dark ? Color(0xe5edf2) : Color(0x172b36),
            dark ? Color(0x51d5bc) : Color(0x087f70),
            dark ? Color(0x102b26) : Color(0xffffff),
            dark ? Color(0x66818e) : Color(0x6d8290),
            dark ? Color(0x263740) : Color(0xe5ebef),
            dark ? Color(0x96aab5) : Color(0x566b78)));
        theme = theme
            .With(InputHorizontalPadding, 10f).With(InputVerticalPadding, 6f)
            .With(Radius, 4f).With(MarkSize, 22f).With(SwitchSize, 36f).With(Gap, 10f)
            .With(Raised, dark ? Color(0x1a2831) : Color(0xffffff))
            .With(Hover, dark ? Color(0x304650) : Color(0xdce8ec))
            .With(AccentHover, dark ? Color(0x7be5d1) : Color(0x066b60))
            .With(AccentPressed, dark ? Color(0x30b69e) : Color(0x05584f))
            .With(Selection, dark ? Color(0x234b48) : Color(0xd4eee8))
            .With(ThemeTokens.Typography.FontSize, 15f)
            .With(ThemeTokens.Typography.LineHeight, 1.5f);
        return theme.With(Enabled, true);
    }

    private static SRgba<float> Color(int rgb) => new(
        ((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);
}
