namespace Lumyte.Pipelines.Execution;

internal sealed class CpuExecutionContext(SynchronizationContext scheduler, CancellationToken cancellationToken)
{
    internal SynchronizationContext Scheduler { get; } = scheduler;

    internal CancellationToken CancellationToken { get; } = cancellationToken;
}
