namespace Lumyte.Pipelines.Execution;

/// <summary>An opaque typed value belonging to one CPU construction scope; default and foreign values are invalid.</summary>
/// <typeparam name="T">The managed value type.</typeparam>
public readonly struct CpuValue<T>
{
    internal CpuValue(CpuSlot<T> slot)
    {
        Slot = slot;
    }

    internal CpuSlot<T>? Slot { get; }
}
