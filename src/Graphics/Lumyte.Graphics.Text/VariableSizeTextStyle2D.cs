namespace Lumyte.Graphics.Text;

/// <summary>Prepares strings using immutable font settings and a logical size chosen per request.</summary>
/// <param name="context">The owner of the drawing and GPU assets.</param>
/// <param name="shape">The layout backend, which must capture immutable settings and honor the requested size.</param>
/// <param name="halo">Optional fixed halo in logical pixels.</param>
/// <param name="maxLayouts">Maximum number of retained layouts.</param>
public sealed class VariableSizeTextStyle2D(TextDrawingContext2D context, Func<string, float, TextLayout2D> shape, GlyphRunStyle2D? halo = null, int maxLayouts = 4096)
{
    private readonly TextStyleCache2D _cache = new(context, shape, halo, maxLayouts);

    /// <summary>Shapes at the exact logical size and queues drawing preparation.</summary>
    /// <param name="text">Plain Unicode text.</param>
    /// <param name="fontSize">Positive finite size in logical pixels.</param>
    /// <param name="physicalScale">Requested pixels per logical pixel.</param>
    public void Prepare(string text, float fontSize, float physicalScale = 1) => _cache.Prepare(text, fontSize, physicalScale);

    /// <summary>Reads the result for this exact logical size, without doing preparation on a miss.</summary>
    /// <param name="text">Plain Unicode text.</param>
    /// <param name="fontSize">Positive finite size in logical pixels.</param>
    /// <param name="physicalScale">Requested pixels per logical pixel.</param>
    /// <param name="drawing">The ready result, or default on a miss.</param>
    /// <returns>Whether a prepared result was retained.</returns>
    public bool TryGetDrawing(string text, float fontSize, float physicalScale, out PreparedText2D drawing)
        => _cache.TryGetDrawing(text, fontSize, physicalScale, out drawing);

    /// <summary>Prepares, advances and obtains the complete result for this exact logical size.</summary>
    /// <param name="text">Plain Unicode text.</param>
    /// <param name="fontSize">Positive finite size in logical pixels.</param>
    /// <param name="physicalScale">Requested pixels per logical pixel.</param>
    /// <param name="cancellationToken">Cancellation of this wait.</param>
    /// <returns>The complete commands and logical metrics.</returns>
    public ValueTask<PreparedText2D> GetDrawingAsync(string text, float fontSize, float physicalScale = 1, CancellationToken cancellationToken = default)
        => _cache.GetDrawingAsync(text, fontSize, physicalScale, cancellationToken);
}
