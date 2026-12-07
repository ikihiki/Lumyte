namespace Lumyte.Virtualization;

/// <summary>An owned immutable result; the supplied owner must support disposal after asynchronous completion.</summary>
/// <typeparam name="TValue">The immutable value type.</typeparam>
/// <param name="value">The immutable value.</param>
/// <param name="cpuBytes">The nonnegative retained byte charge.</param>
/// <param name="owner">An optional ownership lease, transferred with the result.</param>
public sealed class VirtualContent<TValue>(TValue value, long cpuBytes, IDisposable? owner = null) : IDisposable
{
    private IDisposable? _owner = owner;

    /// <summary>Gets the immutable value.</summary>
    public TValue Value { get; } = value;

    /// <summary>Gets retained CPU bytes, checked at publication.</summary>
    public long CpuBytes { get; } = cpuBytes;

    /// <summary>Returns the ownership lease once.</summary>
    public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Dispose();
}
