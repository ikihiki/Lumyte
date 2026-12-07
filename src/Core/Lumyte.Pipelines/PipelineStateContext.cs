namespace Lumyte.Pipelines;

/// <summary>Provides snapshot reads and one candidate write per slot during an execution.</summary>
public sealed class PipelineStateContext
{
    private readonly PipelineStateStore _store;

    internal PipelineStateContext(PipelineStateStore store)
    {
        _store = store;
    }

    internal bool Active { get; set; } = true;

    /// <summary>Reads the execution's starting value.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The operation result.</returns>
    /// <typeparam name="T">The value type.</typeparam>
    public T Read<T>(PipelineStateSlot<T> slot) => _store.Read(this, slot);

    /// <summary>Transfers a candidate value on successful validation.</summary>
    /// <param name="slot">The slot.</param>
    /// <param name="candidate">The candidate.</param>
    /// <typeparam name="T">The value type.</typeparam>
    public void Write<T>(PipelineStateSlot<T> slot, T candidate) => _store.Write(this, slot, candidate);
}
