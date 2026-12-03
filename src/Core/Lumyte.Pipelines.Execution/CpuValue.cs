namespace Lumyte.Pipelines.Execution;

/// <summary>A typed construction symbol; default and foreign symbols are invalid.</summary>
/// <typeparam name="T">The value type.</typeparam>
public readonly struct CpuValue<T>
{
    internal CpuValue(object owner, int stage)
    {
        Owner = owner;
        Stage = stage;
    }

    internal object? Owner { get; }

    internal int Stage { get; }
}
