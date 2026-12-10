namespace Lumyte.Graphics.Pipelines;

/// <summary>Collects typed invocation values which are snapshotted at admission.</summary>
internal sealed class GraphicsTemplateArguments
{
    private readonly Dictionary<GraphicsTemplateParameter, object?> _values = [];

    /// <summary>Binds an exact typed parameter; borrowed values must remain valid through consumer retirement.</summary>
    /// <typeparam name="T">The parameter type.</typeparam>
    /// <param name="parameter">The definition's parameter identity.</param>
    /// <param name="value">The per-instance value.</param>
    /// <returns>This argument collection.</returns>
    public GraphicsTemplateArguments Set<T>(GraphicsTemplateParameter<T> parameter, T value)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        _values[parameter] = value;
        return this;
    }

    internal Dictionary<GraphicsTemplateParameter, object?> Snapshot(IReadOnlyList<GraphicsTemplateParameter> parameters)
    {
        if (_values.Count != parameters.Count || parameters.Any(parameter => !_values.ContainsKey(parameter)))
        {
            throw new ArgumentException("Every template parameter must be bound exactly once.");
        }

        return new(_values);
    }
}
