namespace Lumyte.Pipelines;

/// <summary>A single-stage completion capability. Default, duplicate and late notifications return false.</summary>
public readonly struct PipelineStageCompletionToken
{
    private readonly IPipelineCompletionSink? _owner;
    private readonly int _stageId;

    internal PipelineStageCompletionToken(IPipelineCompletionSink owner, int stageId)
    {
        _owner = owner;
        _stageId = stageId;
    }

    /// <summary>Reports successful completion, optionally selecting a branch port.</summary>
    /// <param name="selectedPort">True or false branch output.</param>
    /// <returns>Whether this notification was accepted.</returns>
    public bool TryComplete(bool selectedPort = true) => _owner?.End(_stageId, null, false, selectedPort) ?? false;

    /// <summary>Reports failure; an unrequested OperationCanceledException is a fault.</summary>
    /// <param name="error">The original failure.</param>
    /// <returns>Whether this notification was accepted.</returns>
    public bool TryFail(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return _owner?.End(_stageId, error, false, false) ?? false;
    }

    /// <summary>Reports stage cancellation and requests suppression of pending normal work.</summary>
    /// <returns>Whether this notification was accepted.</returns>
    public bool TryCancel() => _owner?.End(_stageId, null, true, false) ?? false;
}
