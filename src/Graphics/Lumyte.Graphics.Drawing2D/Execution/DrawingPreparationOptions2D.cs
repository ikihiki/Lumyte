namespace Lumyte.Graphics.Drawing2D;

/// <summary>Bounds the preparation queue and retained local analysis.</summary>
public sealed record DrawingPreparationOptions2D
{
    /// <summary>Gets the CPU analysis reservation including original commands.</summary>
    public long MaxCpuBytes { get; init; } = 128 * 1024 * 1024;

    /// <summary>Gets the conservative retained-frame allocation limit, including staging and plans.</summary>
    public long MaxGpuBytes { get; init; } = 128 * 1024 * 1024;

    /// <summary>Gets the maximum number of distinct requested content/profile pairs.</summary>
    public int MaxQueuedGroups { get; init; } = 4096;

    internal void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxCpuBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxGpuBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxQueuedGroups);
    }
}
