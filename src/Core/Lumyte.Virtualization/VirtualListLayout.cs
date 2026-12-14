namespace Lumyte.Virtualization;

/// <summary>Pages a uniform list with a single row or column along the cross axis.</summary>
/// <typeparam name="TKey">The stable item identity, unique within the list.</typeparam>
public sealed class VirtualListLayout<TKey> : IVirtualLayout<TKey>
    where TKey : notnull
{
    private readonly VirtualGridLayout<TKey> _grid;

    /// <summary>Initializes a new instance of the <see cref="VirtualListLayout{TKey}"/> class.</summary>
    /// <param name="count">Number of items.</param>
    /// <param name="itemExtent">Positive item length in the scrolling direction.</param>
    /// <param name="crossExtent">Positive length along the other axis.</param>
    /// <param name="key">Resolves a stable key from a zero-based item index.</param>
    /// <param name="axis">Scrolling direction.</param>
    /// <param name="revision">Resolves the content revision from the item index, defaulting to zero.</param>
    public VirtualListLayout(int count, double itemExtent, double crossExtent, Func<int, TKey> key, VirtualAxis axis = VirtualAxis.Vertical, Func<int, long>? revision = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        _grid = axis switch
        {
            VirtualAxis.Vertical => new(1, count, crossExtent, itemExtent, (_, y) => key(y), revision is null ? null : (_, y) => revision(y)),
            VirtualAxis.Horizontal => new(count, 1, itemExtent, crossExtent, (x, _) => key(x), revision is null ? null : (x, _) => revision(x)),
            _ => throw new ArgumentOutOfRangeException(nameof(axis)),
        };
    }

    /// <inheritdoc/>
    public long Generation => _grid.Generation;

    /// <summary>Signals changed key or revision lookup results. Existing continuations expire.</summary>
    public void Invalidate() => _grid.Invalidate();

    /// <summary>Gets the absolute ring address for this layout's item, suitable for the scroll update callback.</summary>
    /// <param name="item">An item returned by this layout.</param>
    /// <returns>The zero-based column and row.</returns>
    public (long Column, long Row) GetAddress(VirtualItem<TKey> item) => _grid.GetAddress(item);

    /// <inheritdoc/>
    public VirtualQueryPage<TKey> Query(VirtualBounds bounds, int maximumItems, object? continuation) => _grid.Query(bounds, maximumItems, continuation);
}
