namespace Lumyte.Pipelines.Execution;

/// <summary>A typed definition symbol, never a live execution slot.</summary>
/// <typeparam name="T">The value type.</typeparam>
public readonly struct CpuTemplateValue<T>
{
    internal CpuTemplateValue(object owner, int stage)
    {
        Owner = owner;
        Stage = stage;
    }

    internal object? Owner { get; }

    internal int Stage { get; }
}
