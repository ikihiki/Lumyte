namespace Lumyte.Graphics.Text;

/// <summary>Prepares strings with a single logical font size and immutable shaping settings.</summary>
/// <param name="context">The owner of the drawing and GPU assets.</param>
/// <param name="shape">The layout backend, which must capture immutable settings and honor the requested size.</param>
/// <param name="fontSize">Positive finite size in logical pixels.</param>
/// <param name="halo">Optional fixed halo in logical pixels.</param>
/// <param name="maxLayouts">Maximum number of retained layouts.</param>
public sealed class FixedSizeTextStyle2D(TextDrawingContext2D context, Func<string, float, TextLayout2D> shape, float fontSize, GlyphRunStyle2D? halo = null, int maxLayouts = 4096)
{
    private readonly TextStyleCache2D _cache = new(context, shape, halo, maxLayouts);

    /// <summary>Gets the size in logical pixels.</summary>
    public float FontSize { get; } = TextStyleCache2D.Positive(fontSize, nameof(fontSize));

    /// <summary>Shapes a string if needed and queues its drawing for the next advances of the context.</summary>
    /// <param name="text">Plain Unicode text.</param>
    /// <param name="physicalScale">Requested pixels per logical pixel.</param>
    public void Prepare(string text, float physicalScale = 1) => _cache.Prepare(text, FontSize, physicalScale);

    /// <summary>Reads the published result. A miss does not shape, allocate commands, or request preparation.</summary>
    /// <param name="text">Plain Unicode text.</param>
    /// <param name="physicalScale">Requested pixels per logical pixel.</param>
    /// <param name="drawing">The ready result, or default on a miss.</param>
    /// <returns>Whether a prepared result was retained.</returns>
    public bool TryGetDrawing(string text, float physicalScale, out PreparedText2D drawing)
        => _cache.TryGetDrawing(text, FontSize, physicalScale, out drawing);

    /// <summary>Prepares, advances and obtains the complete result.</summary>
    /// <param name="text">Plain Unicode text.</param>
    /// <param name="physicalScale">Requested pixels per logical pixel.</param>
    /// <param name="cancellationToken">Cancellation of this wait.</param>
    /// <returns>The complete commands and logical metrics.</returns>
    public ValueTask<PreparedText2D> GetDrawingAsync(string text, float physicalScale = 1, CancellationToken cancellationToken = default)
        => _cache.GetDrawingAsync(text, FontSize, physicalScale, cancellationToken);
}
