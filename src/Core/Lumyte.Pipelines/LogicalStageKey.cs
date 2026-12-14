namespace Lumyte.Pipelines;

/// <summary>Identifies what to execute, never where to execute it.</summary>
public readonly record struct LogicalStageKey
{
    /// <summary>Initializes a new instance of the <see cref="LogicalStageKey"/> struct.</summary>
    /// <param name="id">A nonempty stable identifier.</param>
    public LogicalStageKey(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        Id = id;
    }

    /// <summary>Gets the logical identifier; default is invalid.</summary>
    public string Id { get; }
}
