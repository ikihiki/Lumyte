using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Lumyte.Pipelines.Execution")]

namespace Lumyte.Pipelines;

/// <summary>A typed definition-local state identifier.</summary>
/// <typeparam name="T">The value type.</typeparam>
public readonly struct PipelineStateSlot<T>
{
    internal PipelineStateSlot(object owner, int index)
    {
        Owner = owner;
        Index = index;
    }

    internal object? Owner { get; }

    internal int Index { get; }
}
