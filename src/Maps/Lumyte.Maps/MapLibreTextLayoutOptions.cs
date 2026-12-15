namespace Lumyte.Maps;

/// <summary>Immutable typographic contract honored by an application text-preparation backend.</summary>
public sealed class MapLibreTextLayoutOptions
{
    /// <summary>Initializes a new instance of the <see cref="MapLibreTextLayoutOptions"/> class.</summary>
    /// <param name="maxWidth">Wrapping width in em; zero disables wrapping.</param>
    /// <param name="lineHeight">Positive em line-height multiplier.</param>
    /// <param name="letterSpacing">Signed em letter spacing, bounded to64 in magnitude.</param>
    /// <param name="justify">Literal left, center or right alignment.</param>
    public MapLibreTextLayoutOptions(float maxWidth = 10, float lineHeight = 1.2f, float letterSpacing = 0, string justify = "center")
    {
        if (!float.IsFinite(maxWidth) || maxWidth < 0 || maxWidth > 1024
            || !float.IsFinite(lineHeight) || lineHeight <= 0 || lineHeight > 64
            || !float.IsFinite(letterSpacing) || Math.Abs(letterSpacing) > 64
            || justify is not ("left" or "center" or "right"))
        {
            throw new ArgumentException("Prepared text layout options exceed supported bounds.");
        }

        MaxWidth = maxWidth;
        LineHeight = lineHeight;
        LetterSpacing = letterSpacing;
        Justify = justify;
    }

    /// <summary>Gets the em wrapping width; zero disables wrapping.</summary>
    public float MaxWidth { get; }

    /// <summary>Gets the em line-height multiplier.</summary>
    public float LineHeight { get; }

    /// <summary>Gets the em letter spacing.</summary>
    public float LetterSpacing { get; }

    /// <summary>Gets the literal paragraph justification.</summary>
    public string Justify { get; }
}
