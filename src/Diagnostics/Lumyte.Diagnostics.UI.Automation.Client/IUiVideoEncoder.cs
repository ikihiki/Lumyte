namespace Lumyte.Diagnostics.UI.Automation.Client;

/// <summary>Owns operator-local encoder input and unpublished output.</summary>
internal interface IUiVideoEncoder : IAsyncDisposable
{
    /// <summary>Writes one complete PNG output frame.</summary>
    /// <param name="png">A complete source image.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>Write completion.</returns>
    ValueTask WriteAsync(ReadOnlyMemory<byte> png, CancellationToken cancellationToken);

    /// <summary>Finalizes and publishes the output only on success.</summary>
    /// <param name="cancellationToken">Cancels finalization.</param>
    /// <returns>Publication completion.</returns>
    Task CompleteAsync(CancellationToken cancellationToken);
}
