namespace Lumyte.Virtualization;

/// <summary>An immutable visible placement and its CPU availability.</summary>
/// <typeparam name="TKey">The stable key type.</typeparam>
/// <typeparam name="TValue">The immutable content type.</typeparam>
/// <param name="Item">The current placement.</param>
/// <param name="State">The availability state.</param>
/// <param name="Value">The value, valid only in Ready state.</param>
/// <param name="Error">The preparation or admission error.</param>
public sealed record VirtualVisibleItem<TKey, TValue>(VirtualItem<TKey> Item, VirtualItemState State, TValue? Value, Exception? Error)
    where TKey : notnull;
