namespace Lumyte.Pipelines;

/// <summary>Immutable logical call-site metadata; contains no work instance or execution target.</summary>
public readonly record struct PipelineStageDefinition
{
    /// <summary>Initializes a new instance of the <see cref="PipelineStageDefinition"/> struct.</summary>
    /// <param name="key">What to execute; validated by graph construction.</param>
    /// <param name="join">Combines all incoming conditions after all predecessors terminate.</param>
    /// <param name="cleanup">Allows execution after cancellation or failure.</param>
    public PipelineStageDefinition(LogicalStageKey key, PipelineJoin join = PipelineJoin.All, bool cleanup = false)
    {
        Key = key;
        Join = join;
        Cleanup = cleanup;
    }

    /// <summary>Gets the logical work identifier.</summary>
    public LogicalStageKey Key { get; }

    /// <summary>Gets the incoming-condition combination rule.</summary>
    public PipelineJoin Join { get; }

    /// <summary>Gets a value indicating whether this stage remains eligible during cancellation or failure.</summary>
    public bool Cleanup { get; }
}
