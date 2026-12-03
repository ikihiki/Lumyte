namespace Lumyte.Pipelines.Execution;

internal sealed class CpuExecutionContext(SynchronizationContext scheduler, CancellationToken cancellationToken)
{
    private int _aborted;

    internal SynchronizationContext Scheduler { get; } = scheduler;

    internal CancellationToken CancellationToken { get; } = cancellationToken;

    internal bool IsStopping => CancellationToken.IsCancellationRequested || Volatile.Read(ref _aborted) != 0;

    internal void AbortPending() => Interlocked.Exchange(ref _aborted, 1);
}
