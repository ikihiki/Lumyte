namespace Lumyte.Pipelines;
/// <summary>Session admission and exclusive ownership bounds.</summary>
public sealed record PipelineSessionOptions
{
    /// <summary>Gets the maximum admitted executions including the active execution.</summary>
    public int MaxPendingRuns { get; init; } = 2;

    /// <summary>Gets the maximum owned values including failed retirements.</summary>
    public int MaxOwnedValues { get; init; } = 1024;
}
