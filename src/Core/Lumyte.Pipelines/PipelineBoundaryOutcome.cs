namespace Lumyte.Pipelines;

/// <summary>The observed terminal result of an entered boundary, before its exit hook runs.</summary>
/// <remarks>A faulted OperationCanceledException remains Error, not cancellation. The selected port is meaningful only on success.</remarks>
public readonly record struct PipelineBoundaryOutcome
{
    internal PipelineBoundaryOutcome(Exception? error, bool canceled, bool selectedPort)
    {
        Error = error;
        IsCanceled = canceled;
        SelectedPort = selectedPort;
    }

    /// <summary>Gets the original boundary fault, if any.</summary>
    public Exception? Error { get; }

    /// <summary>Gets a value indicating whether the boundary reported cancellation.</summary>
    public bool IsCanceled { get; }

    /// <summary>Gets a value indicating whether the successful boundary selected the true port.</summary>
    public bool SelectedPort { get; }
}
