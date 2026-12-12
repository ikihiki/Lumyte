using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Graphics.Text.Parley;

/// <summary>Creates immutable string drawing styles backed by Parley shaping.</summary>
public sealed unsafe partial class ParleyTextEngine2D
{
    private ulong _fontRevision;

    /// <summary>Creates a string drawing style with fixed settings and a fixed logical font size.</summary>
    /// <param name="context">The context that owns drawing preparation and GPU assets.</param>
    /// <param name="options">The plain text layout settings, including the logical font size.</param>
    /// <param name="paint">Optional fixed paint.</param>
    /// <param name="halo">Optional round halo.</param>
    /// <param name="maxLayouts">The style's retained layout limit.</param>
    /// <returns>A style whose font settings are copied at creation.</returns>
    public FixedSizeTextStyle2D CreateFixedSizeStyle(TextDrawingContext2D context, ParleyTextOptions2D options, PaintGraph2D? paint = null, GlyphRunStyle2D? halo = null, int maxLayouts = 4096)
        => new(context, CaptureStyleShaper(options, paint), options.FontSize, halo, maxLayouts);

    /// <summary>Creates a string drawing style with fixed font settings and a logical size chosen per request.</summary>
    /// <param name="context">The context that owns drawing preparation and GPU assets.</param>
    /// <param name="options">The plain text settings. Requests supply their own logical size.</param>
    /// <param name="paint">Optional fixed paint.</param>
    /// <param name="halo">Optional round halo.</param>
    /// <param name="maxLayouts">The style's retained layout limit.</param>
    /// <returns>A style whose font settings are copied at creation.</returns>
    public VariableSizeTextStyle2D CreateVariableSizeStyle(TextDrawingContext2D context, ParleyTextOptions2D options, PaintGraph2D? paint = null, GlyphRunStyle2D? halo = null, int maxLayouts = 4096)
        => new(context, CaptureStyleShaper(options, paint), halo, maxLayouts);

    private Func<string, float, TextLayout2D> CaptureStyleShaper(ParleyTextOptions2D options, PaintGraph2D? paint)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.TextRuns is null || options.TextRuns.Count != 0)
        {
            throw new ArgumentException("A string drawing style cannot contain ranges tied to a particular string.", nameof(options));
        }

        ParleyTextOptions2D snapshot = options with
        {
            FallbackFontFamilies = options.FallbackFontFamilies.ToArray(),
            FontFeatures = options.FontFeatures.ToArray(),
            FontVariations = options.FontVariations.ToArray(),
            TextRuns = [],
        };
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ulong revision = _fontRevision;
            return (text, size) =>
            {
                lock (_sync)
                {
                    if (_fontRevision != revision)
                    {
                        throw new InvalidOperationException("The font registry changed. Create a new text drawing style.");
                    }

                    return CreateLayout(text, snapshot with { FontSize = size }, paint);
                }
            };
        }
    }
}
