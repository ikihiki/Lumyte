namespace Lumyte.Virtualization;

/// <summary>Pages a finite uniform grid in row-major order without allocating the full grid.</summary>
/// <typeparam name="TKey">The stable cell identity, unique within the grid.</typeparam>
public sealed class VirtualGridLayout<TKey> : IVirtualLayout<TKey>
    where TKey : notnull
{
    private readonly int _columns;
    private readonly int _rows;
    private readonly double _cellWidth;
    private readonly double _cellHeight;
    private readonly Func<int, int, TKey> _key;
    private readonly Func<int, int, long>? _revision;

    /// <summary>Initializes a new instance of the <see cref="VirtualGridLayout{TKey}"/> class.</summary>
    /// <param name="columns">Number of columns.</param>
    /// <param name="rows">Number of rows.</param>
    /// <param name="cellWidth">Positive column width.</param>
    /// <param name="cellHeight">Positive row height.</param>
    /// <param name="key">Resolves a key from the zero-based column and row.</param>
    /// <param name="revision">Resolves a content revision from the column and row, defaulting to zero.</param>
    public VirtualGridLayout(int columns, int rows, double cellWidth, double cellHeight, Func<int, int, TKey> key, Func<int, int, long>? revision = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentOutOfRangeException.ThrowIfNegative(columns);
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        if (!(cellWidth > 0 && double.IsFinite(columns * cellWidth)))
        {
            throw new ArgumentOutOfRangeException(nameof(cellWidth));
        }

        if (!(cellHeight > 0 && double.IsFinite(rows * cellHeight)))
        {
            throw new ArgumentOutOfRangeException(nameof(cellHeight));
        }

        (_columns, _rows, _cellWidth, _cellHeight, _key, _revision) = (columns, rows, cellWidth, cellHeight, key, revision);
    }

    /// <inheritdoc/>
    public long Generation { get; private set; }

    /// <summary>Signals changed key or revision lookup results. Existing continuations expire.</summary>
    public void Invalidate() => Generation++;

    /// <summary>Gets the absolute ring address for this layout's item, suitable for the scroll update callback.</summary>
    /// <param name="item">An item returned by this layout.</param>
    /// <returns>The zero-based column and row.</returns>
    public (long Column, long Row) GetAddress(VirtualItem<TKey> item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Order < 0 || item.Order >= (long)_columns * _rows)
        {
            throw new ArgumentOutOfRangeException(nameof(item));
        }

        return (item.Order % _columns, item.Order / _columns);
    }

    /// <inheritdoc/>
    public VirtualQueryPage<TKey> Query(VirtualBounds bounds, int maximumItems, object? continuation)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumItems);
        long offset = 0;
        if (continuation is not null)
        {
            if (continuation is not Cursor cursor || cursor.Layout != this || cursor.Generation != Generation || cursor.Bounds != bounds)
            {
                throw new ArgumentException("The continuation must match the layout, generation and query bounds.", nameof(continuation));
            }

            offset = cursor.Offset;
        }

        (int left, int right) = VirtualIndexRange.Calculate(_columns, _cellWidth, bounds.X, bounds.Width);
        (int top, int bottom) = VirtualIndexRange.Calculate(_rows, _cellHeight, bounds.Y, bounds.Height);
        int width = right - left;
        long count = (long)width * (bottom - top);
        var items = new VirtualItem<TKey>[Math.Min(maximumItems, count - offset)];
        for (int i = 0; i < items.Length; i++, offset++)
        {
            int column = left + (int)(offset % width);
            int row = top + (int)(offset / width);
            var cell = new VirtualBounds(column * _cellWidth, row * _cellHeight, _cellWidth, _cellHeight);
            items[i] = new(_key(column, row), _revision?.Invoke(column, row) ?? 0, cell, ((long)row * _columns) + column);
        }

        return new(items, offset < count ? new Cursor(this, Generation, bounds, offset) : null);
    }

    private sealed record Cursor(VirtualGridLayout<TKey> Layout, long Generation, VirtualBounds Bounds, long Offset);
}
