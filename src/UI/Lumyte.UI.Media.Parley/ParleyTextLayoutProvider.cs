using Lumyte.Graphics.Text;
using Lumyte.Graphics.Text.Parley;

namespace Lumyte.UI.Media.Parley;

/// <summary>Shapes display-only text using a borrowed, explicitly configured Parley engine.</summary>
public sealed class ParleyTextLayoutProvider : ITextLayoutProvider
{
    private readonly ParleyTextEngine2D _engine;
    private readonly ParleyTextOptions2D _options;

    /// <summary>Initializes a new instance of the <see cref="ParleyTextLayoutProvider"/> class.</summary>
    /// <param name="engine">The borrowed engine; registration and disposal remain with its owner.</param>
    /// <param name="options">Paragraph options; all supplied lists are copied.</param>
    public ParleyTextLayoutProvider(ParleyTextEngine2D engine, ParleyTextOptions2D? options = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _engine = engine;
        options ??= new();
        _options = options with
        {
            IncludeEditingGeometry = false,
            FallbackFontFamilies = options.FallbackFontFamilies.ToArray(),
            FontFeatures = options.FontFeatures.ToArray(),
            FontVariations = options.FontVariations.ToArray(),
            TextRuns = options.TextRuns.ToArray(),
        };
    }

    /// <inheritdoc/>
    public TextLayout2D CreateLayout(string value, float maximumWidth, Lumyte.UI.Styling.TextStyle? style = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (float.IsNaN(maximumWidth) || maximumWidth < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumWidth));
        }

        return maximumWidth == 0
            ? TextLayout2D.FromDrawings(value, default, default, 0, [])
            : _engine.CreateLayout(value, Options(value, maximumWidth, style), style?.Foreground is { } color ? Lumyte.Graphics.Drawing2D.PaintGraph2D.Solid(color) : null);
    }

    private ParleyTextOptions2D Options(string text, float width, Lumyte.UI.Styling.TextStyle? style)
    {
        style?.Validate();
        ParleyTextOptions2D options = _options with
        {
            WrappingLength = width == 0 ? float.PositiveInfinity : width,
            FontFamily = style?.FontFamily ?? _options.FontFamily,
            FontSize = style?.FontSize ?? _options.FontSize,
            LineHeight = style?.LineHeight ?? _options.LineHeight,
            LetterSpacing = style?.LetterSpacing ?? _options.LetterSpacing,
        };
        if (style is not null && text.Length > 0 && (style.FontWeight is not null || style.Italic is not null))
        {
            options = options with
            {
                TextRuns = new[] { new ParleyTextRun2D { Start = 0, End = text.Length, FontWeight = style.FontWeight, Italic = style.Italic } }.Concat(_options.TextRuns).ToArray(),
            };
        }

        return options;
    }
}
