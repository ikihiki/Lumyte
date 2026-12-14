namespace Lumyte.Virtualization;

/// <summary>A bounded query page. Null continuation means the query is complete.</summary>
/// <typeparam name="TKey">The stable key type.</typeparam>
/// <param name="Items">The returned descriptors.</param>
/// <param name="Continuation">The next page's position, or null.</param>
public sealed record VirtualQueryPage<TKey>(IReadOnlyList<VirtualItem<TKey>> Items, object? Continuation)
    where TKey : notnull;
