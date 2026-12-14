namespace Lumyte.Virtualization;

/// <summary>Provides bounded pages from an owner-thread layout index.</summary>
/// <typeparam name="TKey">The stable key type.</typeparam>
public interface IVirtualLayout<TKey>
    where TKey : notnull
{
    /// <summary>Gets the generation of placement, order and revision information.</summary>
    long Generation { get; }

    /// <summary>Queries a page. Continuations are valid only within this generation.</summary>
    /// <param name="bounds">The search region.</param>
    /// <param name="maximumItems">The positive result limit.</param>
    /// <param name="continuation">The preceding page's continuation, or null.</param>
    /// <returns>A bounded page, in stable order for equal item orders.</returns>
    VirtualQueryPage<TKey> Query(VirtualBounds bounds, int maximumItems, object? continuation);
}
