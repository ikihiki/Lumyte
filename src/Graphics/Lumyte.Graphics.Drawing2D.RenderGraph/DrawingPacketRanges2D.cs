namespace Lumyte.Graphics.Drawing2D.RenderGraph;

// Suballocation identities survive changes to visibility and painter order.
internal sealed class DrawingPacketRanges2D(ulong capacity)
{
    private readonly List<(ulong Offset, ulong Count)> _free = [(0, capacity)];

    internal ulong? Rent(ulong count, ulong alignment)
    {
        for (int index = 0; index < _free.Count; index++)
        {
            (ulong offset, ulong length) = _free[index];
            ulong start = checked(((offset + alignment - 1) / alignment) * alignment);
            if (start - offset > length || count > length - (start - offset))
            {
                continue;
            }

            _free.RemoveAt(index);
            if (start > offset)
            {
                _free.Insert(index++, (offset, start - offset));
            }

            ulong end = checked(start + count);
            if (end < offset + length)
            {
                _free.Insert(index, (end, offset + length - end));
            }

            return start;
        }

        return null;
    }

    internal void Return(ulong offset, ulong count)
    {
        int index = _free.FindIndex(range => range.Offset > offset);
        if (index < 0)
        {
            index = _free.Count;
        }

        _free.Insert(index, (offset, count));
        if (index > 0 && _free[index - 1].Offset + _free[index - 1].Count == offset)
        {
            (ulong before, ulong length) = _free[index - 1];
            _free[index - 1] = (before, length + count);
            _free.RemoveAt(index--);
        }

        if (index + 1 < _free.Count && _free[index].Offset + _free[index].Count == _free[index + 1].Offset)
        {
            _free[index] = (_free[index].Offset, _free[index].Count + _free[index + 1].Count);
            _free.RemoveAt(index + 1);
        }
    }
}
