namespace Lumyte.Graphics.Text;

/// <summary>Groups requests for one independently prepared item on a shared text context.</summary>
/// <remarks>Use sequentially with all other operations on the owning context. Dispose before leaving
/// the item to withdraw unfinished requests. Glyph generation and uploads remain shared.</remarks>
public sealed class TextDrawingBatch2D : IDisposable
{
    private readonly HashSet<TextDrawingContext2D.Publication> _requests = [];
    private TextDrawingContext2D? _owner;

    internal TextDrawingBatch2D(TextDrawingContext2D owner)
    {
        _owner = owner;
    }

    private TextDrawingContext2D Owner => _owner ?? throw new ObjectDisposedException(nameof(TextDrawingBatch2D));

    /// <summary>Requests a drawing and joins any existing preparation for the same run.</summary>
    /// <param name="run">Immutable shaped text.</param>
    /// <param name="physicalScale">Positive finite run-to-pixel scale.</param>
    /// <param name="style">Optional round halo.</param>
    /// <returns>Whether the result is available, accepted for publication, or needs retrying.</returns>
    public TextDrawingAdmission2D Prepare(GlyphRun2D run, float physicalScale = 1, GlyphRunStyle2D? style = null)
        => Owner.RequestDrawing(run, physicalScale, style, _requests);

    /// <summary>Publishes only this batch's accepted requests, leaving unrelated publications pending.</summary>
    /// <param name="cancellationToken">Withdraws this batch's remaining requests on cancellation.</param>
    /// <returns>Completion of accepted requests. Published drawings remain subject to normal cache eviction.</returns>
    /// <remarks>Await before continuing to use the context. The batch can be reused after completion.</remarks>
    public async ValueTask CompleteAsync(CancellationToken cancellationToken = default)
    {
        TextDrawingContext2D owner = Owner;
        try
        {
            await owner.CompleteRequestsAsync(_requests, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            owner.Withdraw(_requests);
            throw;
        }
    }

    /// <summary>Withdraws any unfinished requests held solely by this batch.</summary>
    public void Dispose()
    {
        _owner?.Withdraw(_requests);
        _owner = null;
    }
}
