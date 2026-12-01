namespace Lumyte.Pipelines;

/// <summary>Finite capacities: stages and edges before builder growth, controls before compiled storage allocation.</summary>
public sealed class PipelineBudget
{
    /// <summary>Gets the maximum stage count.</summary>
    public int MaxStages { get; init; } = 65536;

    /// <summary>Gets the maximum dependency count.</summary>
    public int MaxEdges { get; init; } = 262144;

    /// <summary>Gets the maximum multiple-predecessor control count.</summary>
    public int MaxControls { get; init; } = 65536;
}
