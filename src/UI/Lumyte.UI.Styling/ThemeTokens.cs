using Lumyte.Mathematics.Colors;

namespace Lumyte.UI.Styling;

/// <summary>Standard semantic token identities shared by themes and custom components.</summary>
public static class ThemeTokens
{
    /// <summary>Standard semantic colors.</summary>
    public static class Colors
    {
        /// <summary>Gets the Surface color identity.</summary>
        public static ThemeToken<SRgba<float>> Surface { get; } = new("Colors.Surface");

        /// <summary>Gets the OnSurface color identity.</summary>
        public static ThemeToken<SRgba<float>> OnSurface { get; } = new("Colors.OnSurface");

        /// <summary>Gets the Primary color identity.</summary>
        public static ThemeToken<SRgba<float>> Primary { get; } = new("Colors.Primary");

        /// <summary>Gets the OnPrimary color identity.</summary>
        public static ThemeToken<SRgba<float>> OnPrimary { get; } = new("Colors.OnPrimary");

        /// <summary>Gets the Outline color identity.</summary>
        public static ThemeToken<SRgba<float>> Outline { get; } = new("Colors.Outline");

        /// <summary>Gets the DisabledSurface color identity.</summary>
        public static ThemeToken<SRgba<float>> DisabledSurface { get; } = new("Colors.DisabledSurface");

        /// <summary>Gets the OnDisabledSurface color identity.</summary>
        public static ThemeToken<SRgba<float>> OnDisabledSurface { get; } = new("Colors.OnDisabledSurface");
    }

    /// <summary>Standard body typography tokens; values never own font resources.</summary>
    public static class Typography
    {
        /// <summary>Gets the body FontSize identity.</summary>
        public static ThemeToken<float> FontSize { get; } = new("Typography.FontSize");

        /// <summary>Gets the body FontWeight identity.</summary>
        public static ThemeToken<float> FontWeight { get; } = new("Typography.FontWeight");

        /// <summary>Gets the body Italic identity.</summary>
        public static ThemeToken<bool> Italic { get; } = new("Typography.Italic");

        /// <summary>Gets the body LineHeight identity.</summary>
        public static ThemeToken<float> LineHeight { get; } = new("Typography.LineHeight");

        /// <summary>Gets the body LetterSpacing identity.</summary>
        public static ThemeToken<float> LetterSpacing { get; } = new("Typography.LetterSpacing");
    }
}
