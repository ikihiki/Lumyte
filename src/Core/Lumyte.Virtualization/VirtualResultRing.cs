using System.Diagnostics.CodeAnalysis;

namespace Lumyte.Virtualization;

/// <summary>Owns completed results in a fixed grid whose rows and columns wrap independently.</summary>
/// <remarks>
/// Use a single row or column for a linear list. Serialize operations on the owner thread.
/// Finish producing each result before storing it. A borrowed result must be released by its consumer
/// before a mutation that could evict it, including any outstanding GPU reads.
/// </remarks>
/// <typeparam name="TKey">The complete rendering identity, including revision and any rendering parameters.</typeparam>
/// <typeparam name="TValue">An exclusively owned result whose disposal does not throw or reenter the ring.</typeparam>
public sealed class VirtualResultRing<TKey, TValue> : IDisposable
    where TKey : notnull
    where TValue : class, IDisposable
{
    private readonly LinkedListNode<Entry>?[] _slots;
    private readonly LinkedList<Entry> _byAge = new();
    private readonly HashSet<TValue> _owned = new(ReferenceEqualityComparer.Instance);
    private long _visibleX;
    private long _visibleY;
    private int _visibleColumns;
    private int _visibleRows;
    private bool _disposed;

    /// <summary>Initializes a new instance of the <see cref="VirtualResultRing{TKey, TValue}"/> class.</summary>
    /// <param name="columns">The positive horizontal period in cells.</param>
    /// <param name="rows">The positive vertical period in cells.</param>
    /// <param name="maxBytes">The positive limit for the combined charge of retained results.</param>
    public VirtualResultRing(int columns, int rows, long maxBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(columns, Array.MaxLength / rows);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        Columns = columns;
        Rows = rows;
        MaxBytes = maxBytes;
        _slots = new LinkedListNode<Entry>?[columns * rows];
    }

    /// <summary>Gets the horizontal period in cells.</summary>
    public int Columns { get; }

    /// <summary>Gets the vertical period in cells.</summary>
    public int Rows { get; }

    /// <summary>Gets the retained byte limit.</summary>
    public long MaxBytes { get; }

    /// <summary>Gets the number of occupied slots.</summary>
    public int Count => _byAge.Count;

    /// <summary>Gets the total byte charge of retained results.</summary>
    public long RetainedBytes { get; private set; }

    /// <summary>Protects a half-open rectangle of cells against eviction. Moving the rectangle does not move or discard results.</summary>
    /// <remarks>A new result may still replace the previous revision at the same coordinates. An empty rectangle clears protection.</remarks>
    /// <param name="x">The first absolute column.</param>
    /// <param name="y">The first absolute row.</param>
    /// <param name="columns">The nonnegative number of visible columns.</param>
    /// <param name="rows">The nonnegative number of visible rows.</param>
    public void SetVisibleRange(long x, long y, int columns, int rows)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(columns);
        ArgumentOutOfRangeException.ThrowIfNegative(rows);
        (_visibleX, _visibleY, _visibleColumns, _visibleRows) = (x, y, columns, rows);
    }

    /// <summary>Checks membership without updating the result's eviction order.</summary>
    /// <param name="x">The absolute column.</param>
    /// <param name="y">The absolute row.</param>
    /// <param name="key">The required rendering identity.</param>
    /// <returns>Whether both coordinates and the key matched.</returns>
    public bool Contains(long x, long y, TKey key) => Find(x, y, key) is not null;

    /// <summary>Borrows the matching result and marks it as recently used.</summary>
    /// <param name="x">The absolute column.</param>
    /// <param name="y">The absolute row.</param>
    /// <param name="key">The required rendering identity.</param>
    /// <param name="value">The borrowed result while it remains in the ring, or null on a miss.</param>
    /// <returns>Whether both coordinates and the key matched.</returns>
    public bool TryGet(long x, long y, TKey key, [NotNullWhen(true)] out TValue? value)
    {
        if (Find(x, y, key) is not { } node)
        {
            value = null;
            return false;
        }

        if (node != _byAge.Last)
        {
            _byAge.Remove(node);
            _byAge.AddLast(node);
        }

        value = node.Value.Result;
        return true;
    }

    /// <summary>Stores a completed result, replacing its slot and evicting the least recently used nonvisible results if needed.</summary>
    /// <param name="x">The absolute column.</param>
    /// <param name="y">The absolute row.</param>
    /// <param name="key">The complete rendering identity.</param>
    /// <param name="value">The exclusively owned result. Ownership transfers only on success.</param>
    /// <param name="bytes">The nonnegative retained charge.</param>
    /// <returns>False if the slot is protected or the charge cannot fit. Rejection leaves the ring unchanged.</returns>
    public bool TryStore(long x, long y, TKey key, TValue value, long bytes)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        if (_owned.Contains(value))
        {
            throw new ArgumentException("The ring already owns this result.", nameof(value));
        }

        int slot = Slot(x, y);
        LinkedListNode<Entry>? prior = _slots[slot];
        if (bytes > MaxBytes || (prior is not null && (prior.Value.X != x || prior.Value.Y != y) && IsVisible(prior.Value)))
        {
            return false;
        }

        long excess = RetainedBytes - (prior?.Value.Bytes ?? 0) - (MaxBytes - bytes);
        if (excess > 0 && !TryEvict(excess, prior))
        {
            return false;
        }

        if (prior is not null)
        {
            Release(prior);
        }

        _slots[slot] = _byAge.AddLast(new Entry(x, y, key, value, bytes));
        _owned.Add(value);
        RetainedBytes += bytes;
        return true;
    }

    /// <summary>Explicitly invalidates the matching result, including a visible one.</summary>
    /// <param name="x">The absolute column.</param>
    /// <param name="y">The absolute row.</param>
    /// <param name="key">The rendering identity to invalidate.</param>
    /// <returns>Whether the result was found and disposed.</returns>
    public bool Remove(long x, long y, TKey key)
    {
        if (Find(x, y, key) is not { } node)
        {
            return false;
        }

        Release(node);
        return true;
    }

    /// <summary>Disposes all retained results and preserves the visible range.</summary>
    public void Clear()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        while (_byAge.First is { } node)
        {
            Release(node);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (!_disposed)
        {
            Clear();
            _disposed = true;
        }
    }

    private static int Wrap(long coordinate, int period)
    {
        int remainder = (int)(coordinate % period);
        return remainder < 0 ? remainder + period : remainder;
    }

    private static bool InRange(long coordinate, long start, int count)
        => coordinate >= start && unchecked((ulong)(coordinate - start)) < (uint)count;

    private int Slot(long x, long y) => (Wrap(y, Rows) * Columns) + Wrap(x, Columns);

    private bool IsVisible(Entry entry) => InRange(entry.X, _visibleX, _visibleColumns) && InRange(entry.Y, _visibleY, _visibleRows);

    private LinkedListNode<Entry>? Find(long x, long y, TKey key)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(key);
        LinkedListNode<Entry>? node = _slots[Slot(x, y)];
        return node is not null && node.Value.X == x && node.Value.Y == y && EqualityComparer<TKey>.Default.Equals(node.Value.Key, key) ? node : null;
    }

    private bool TryEvict(long excess, LinkedListNode<Entry>? prior)
    {
        // Check the full cost before releasing any victim. The slot being replaced was already credited.
        var victims = new List<LinkedListNode<Entry>>();
        for (LinkedListNode<Entry>? node = _byAge.First; node is not null; node = node.Next)
        {
            if (node == prior || node.Value.Bytes == 0 || IsVisible(node.Value))
            {
                continue;
            }

            victims.Add(node);
            excess -= node.Value.Bytes;
            if (excess <= 0)
            {
                foreach (LinkedListNode<Entry> victim in victims)
                {
                    Release(victim);
                }

                return true;
            }
        }

        return false;
    }

    private void Release(LinkedListNode<Entry> node)
    {
        Entry entry = node.Value;
        _slots[Slot(entry.X, entry.Y)] = null;
        _byAge.Remove(node);
        _owned.Remove(entry.Result);
        RetainedBytes -= entry.Bytes;
        entry.Result.Dispose();
    }

    private readonly record struct Entry(long X, long Y, TKey Key, TValue Result, long Bytes);
}
