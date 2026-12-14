namespace Lumyte.Pipelines;

/// <summary>Builds immutable state layouts.</summary>
public sealed class PipelineStateLayoutBuilder
{
    private readonly object _owner = new();
    private readonly List<StateDefinition> _definitions = [];
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private bool _built;

    /// <summary>Adds a slot with a borrowed immutable initial value and optional exclusive-value release.</summary>
    /// <param name="name">The name.</param>
    /// <param name="initial">The initial.</param>
    /// <param name="release">The release.</param>
    /// <returns>The operation result.</returns>
    /// <typeparam name="T">The value type.</typeparam>
    public PipelineStateSlot<T> State<T>(string name, T initial, Func<T, ValueTask>? release = null)
    {
        if (_built)
        {
            throw new InvalidOperationException("Layout is frozen.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!_names.Add(name))
        {
            throw new ArgumentException("Duplicate state name.", nameof(name));
        }

        int index = _definitions.Count;
        _definitions.Add(new(typeof(T), initial, release is null ? null : value => release((T)value!)));
        return new(_owner, index);
    }

    /// <summary>Freezes the definitions.</summary>
    /// <returns>The operation result.</returns>
    public PipelineStateLayout Build()
    {
        _built = true;
        return new(_owner, _definitions.ToArray());
    }
}
