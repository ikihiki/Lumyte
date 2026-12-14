namespace Lumyte.Virtualization;

/// <summary>Hard admission bounds, including active reservations and pinned snapshots.</summary>
public sealed record VirtualCacheOptions
{
    /// <summary>Gets the positive CPU byte limit.</summary>
    public long MaxCpuBytes { get; init; } = 128 * 1024 * 1024;

    /// <summary>Gets the positive metadata and waiting-request limit.</summary>
    public int MaxEntries { get; init; } = 2048;

    /// <summary>Gets the positive active build limit.</summary>
    public int MaxConcurrentBuilds { get; init; } = 2;
}
