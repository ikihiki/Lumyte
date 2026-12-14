namespace Lumyte.Pipelines.Execution;

/// <summary>Finite instance capacity, snapshotted at registration.</summary>
public sealed record CpuTemplateOptions
{
    /// <summary>Gets the maximum outstanding instances, including observed but undisposed instances.</summary>
    public int MaxInstances { get; init; } = 1;
}
