namespace Lumyte.Virtualization;

/// <summary>One preparation request with an absolute result address, independent of its on-screen position.</summary>
/// <param name="Item">Stable identity, content revision, placement and painter order.</param>
/// <param name="Column">Absolute column, or zero for a vertical list.</param>
/// <param name="Row">Absolute row, or zero for a horizontal list.</param>
/// <typeparam name="TKey">Stable item identifier.</typeparam>
public readonly record struct VirtualScrollItem<TKey>(VirtualItem<TKey> Item, long Column, long Row)
    where TKey : notnull;
