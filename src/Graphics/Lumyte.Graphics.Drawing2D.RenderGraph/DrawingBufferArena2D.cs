using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

// One arena per transfer ABI, memory class and usage. Device slices live with
// their packets. Staging slices are returned independently after publication.
internal sealed class DrawingBufferArena2D<TBuffer>(
    GraphicsRendererStorage owner,
    ulong stride,
    ulong maxBytes,
    ulong byteAlignment,
    Func<ulong, TBuffer> create,
    string? element = null,
    ulong preferredBytes = 65536) : IDisposable
    where TBuffer : class, IDisposable
{
    private readonly List<Page> _pages = [];
    private readonly ulong _alignment = ElementAlignment(byteAlignment, stride);
    private readonly ulong _pageCount = Math.Min(preferredBytes, maxBytes) / stride;
    private Page? _spare;
    private bool _disposed;

    internal int PageCount => _pages.Count;

    public void Dispose()
    {
        _disposed = true;
        foreach (Page page in _pages)
        {
            page.Dispose();
        }

        _spare = null;
        _pages.Clear();
    }

    internal void TrimSpare()
    {
        if (_spare is { } spare)
        {
            _pages.Remove(spare);
            _spare = null;
            spare.Dispose();
        }
    }

    internal Range Rent(ulong count)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (count == 0 || count > maxBytes / stride)
        {
            throw new NotSupportedException("A packet stream exceeds the device buffer capacity.");
        }

        foreach (Page page in _pages)
        {
            if (page.Free.Rent(count, _alignment) is { } offset)
            {
                if (page == _spare)
                {
                    _spare = null;
                }

                page.Users++;
                return new(this, page, offset, count);
            }
        }

        ulong capacity = Math.Max(count, _pageCount);
        long bytes = checked((long)(capacity * stride) + 128);
        IDisposable budget = owner.ReserveRecording(bytes);
        TBuffer? buffer = null;
        try
        {
            buffer = create(capacity);
            var page = new Page(buffer, budget, capacity) { Users = 1 };
            ulong offset = page.Free.Rent(count, _alignment)!.Value;
            _pages.Add(page);
            if (element is not null && GraphicsAllocationProfiling.Log.IsEnabled())
            {
                GraphicsAllocationProfiling.Log.PacketPageCreated(element, capacity, bytes);
            }

            return new(this, page, offset, count);
        }
        catch
        {
            buffer?.Dispose();
            budget.Dispose();
            throw;
        }
    }

    private static ulong ElementAlignment(ulong bytes, ulong elementSize)
    {
        ulong first = Math.Max(1, bytes);
        ulong gcd = first;
        while (elementSize != 0)
        {
            (gcd, elementSize) = (elementSize, gcd % elementSize);
        }

        return first / gcd;
    }

    private void Return(Page page, ulong offset, ulong count)
    {
        if (_disposed)
        {
            return;
        }

        page.Free.Return(offset, count);
        if (--page.Users != 0)
        {
            return;
        }

        // Keep at most one standard empty page. Oversize transfers and extra
        // pages from a short-lived peak do not become permanent reservations.
        if (page.Capacity == _pageCount && _spare is null)
        {
            _spare = page;
            return;
        }

        page.Dispose();
        _pages.Remove(page);
    }

    internal sealed class Page(TBuffer buffer, IDisposable budget, ulong capacity) : IDisposable
    {
        internal TBuffer Buffer { get; } = buffer;

        internal ulong Capacity { get; } = capacity;

        internal DrawingPacketRanges2D Free { get; } = new(capacity);

        internal int Users { get; set; }

        internal bool Initialized { get; set; }

        public void Dispose()
        {
            Buffer.Dispose();
            budget.Dispose();
        }
    }

    internal sealed class Range(DrawingBufferArena2D<TBuffer> arena, Page page, ulong offset, ulong count) : IDisposable
    {
        private bool _disposed;

        internal Page Page { get; } = page;

        internal ulong Offset { get; } = offset;

        public void Dispose()
        {
            if (!_disposed)
            {
                arena.Return(Page, Offset, count);
                _disposed = true;
            }
        }
    }
}
