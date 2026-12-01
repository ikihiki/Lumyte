namespace Lumyte.Pipelines.Execution;

/// <summary>Clears borrowed typed value storage after actual root observation.</summary>
internal interface ICpuSlot
{
    /// <summary>Clears stored values without disposing their referents.</summary>
    void Clear();
}
