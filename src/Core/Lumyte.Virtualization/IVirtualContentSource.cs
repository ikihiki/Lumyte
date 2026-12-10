namespace Lumyte.Virtualization;

/// <summary>Schedules immutable CPU content. Calls must promptly return or yield without blocking the owner.</summary>
/// <typeparam name="TKey">The stable key type.</typeparam>
/// <typeparam name="TValue">The immutable content type.</typeparam>
public interface IVirtualContentSource<TKey, TValue>
    where TKey : notnull
{
    /// <summary>Estimates peak additional CPU storage before work starts.</summary>
    /// <param name="item">The immutable descriptor.</param>
    /// <returns>A positive reservation in bytes.</returns>
    long EstimateCpuBytes(VirtualItem<TKey> item);

    /// <summary>Prepares content, transferring ownership of the result to the viewport.</summary>
    /// <param name="item">The immutable descriptor.</param>
    /// <param name="context">The reservation and cooperative checkpoint.</param>
    /// <param name="cancellationToken">Cancels obsolete work.</param>
    /// <returns>The owned result.</returns>
    ValueTask<VirtualContent<TValue>> PrepareAsync(VirtualItem<TKey> item, VirtualBuildContext context, CancellationToken cancellationToken);
}
