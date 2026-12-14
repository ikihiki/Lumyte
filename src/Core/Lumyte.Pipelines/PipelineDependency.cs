namespace Lumyte.Pipelines;

/// <summary>An immutable directed dependency from Before to After; indices address stage descriptors.</summary>
public readonly record struct PipelineDependency
{
    /// <summary>Initializes a new instance of the <see cref="PipelineDependency"/> struct.</summary>
    /// <param name="before">The predecessor stage index.</param>
    /// <param name="after">The successor stage index.</param>
    /// <param name="condition">The condition on the predecessor's terminal notification.</param>
    public PipelineDependency(int before, int after, PipelineCondition condition = PipelineCondition.Success)
    {
        Before = before;
        After = after;
        Condition = condition;
    }

    /// <summary>Gets the predecessor stage index.</summary>
    public int Before { get; }

    /// <summary>Gets the successor stage index.</summary>
    public int After { get; }

    /// <summary>Gets the terminal condition.</summary>
    public PipelineCondition Condition { get; }
}
