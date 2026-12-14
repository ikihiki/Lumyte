namespace Lumyte.Pipelines.Execution;

/// <summary>Clears borrowed typed value storage after actual root observation.</summary>
internal interface ICpuSlot
{
    /// <summary>Gets a value indicating whether a typed value is available.</summary>
    bool HasValue { get; }

    /// <summary>Clears stored values without disposing their referents.</summary>
    void Clear();
}
