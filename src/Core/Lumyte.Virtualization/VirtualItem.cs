namespace Lumyte.Virtualization;

/// <summary>An immutable layout descriptor; moving bounds does not change content identity.</summary>
/// <typeparam name="TKey">The stable key type.</typeparam>
/// <param name="Key">The stable content key.</param>
/// <param name="Revision">The content revision.</param>
/// <param name="Bounds">The current placement bounds.</param>
/// <param name="Order">The stable drawing order.</param>
public sealed record VirtualItem<TKey>(TKey Key, long Revision, VirtualBounds Bounds, long Order)
    where TKey : notnull;
