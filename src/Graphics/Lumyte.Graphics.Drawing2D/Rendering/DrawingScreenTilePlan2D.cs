using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

// Only output ownership is partitioned. All evaluators keep their root sample coordinates.
internal sealed class DrawingScreenTilePlan2D
{
    private readonly Dictionary<long, List<Range>> _local = [];
    private readonly List<Range> _common = [];
    private readonly uint _width;
    private readonly uint _height;
    private readonly uint _edge;
    private readonly long _columns;
    private readonly long _rows;

    private DrawingScreenTilePlan2D(uint width, uint height, uint edge)
    {
        _width = width;
        _height = height;
        _edge = edge;
        _columns = ((long)width + edge - 1) / edge;
        _rows = ((long)height + edge - 1) / edge;
    }

    internal long Bytes { get; private set; } = 128;

    internal long References { get; private set; }

    internal static DrawingScreenTilePlan2D? Build(IReadOnlyList<Vector4> bounds, uint width, uint height, DrawingTilingOptions2D options)
    {
        options.Validate();
        var plan = new DrawingScreenTilePlan2D(width, height, (uint)options.TileSizePixels);
        if (plan._columns * plan._rows > int.MaxValue)
        {
            return null;
        }

        for (int index = 0; index < bounds.Count; index++)
        {
            Vector4 box = bounds[index];
            long x0 = (long)Math.Clamp(MathF.Floor(box.X), 0, width) / plan._edge;
            long y0 = (long)Math.Clamp(MathF.Floor(box.Y), 0, height) / plan._edge;
            long right = (long)Math.Clamp(MathF.Ceiling(box.Z), 0, width);
            long bottom = (long)Math.Clamp(MathF.Ceiling(box.W), 0, height);
            if (right <= x0 * plan._edge || bottom <= y0 * plan._edge)
            {
                continue;
            }

            long x1 = (right - 1) / plan._edge, y1 = (bottom - 1) / plan._edge;
            if ((x1 - x0 + 1) * (y1 - y0 + 1) > 64)
            {
                plan.Add(plan._common, (uint)index);
            }
            else
            {
                for (long y = y0; y <= y1; y++)
                {
                    for (long x = x0; x <= x1; x++)
                    {
                        long key = (y * plan._columns) + x;
                        if (!plan._local.TryGetValue(key, out List<Range>? ranges))
                        {
                            ranges = [];
                            plan._local.Add(key, ranges);
                            plan.Bytes += 128;
                        }

                        plan.Add(ranges, (uint)index);
                    }
                }
            }

            if (plan.Bytes > options.MaxPlanBytes)
            {
                return null;
            }
        }

        return plan;
    }

    internal IEnumerable<Span> Spans(uint first, uint count)
    {
        IEnumerable<long> tiles = _common.Count == 0 ? _local.Keys.Order() : Enumerable.Range(0, checked((int)Math.Min(_columns * _rows, int.MaxValue))).Select(index => (long)index);
        if (_common.Count != 0 && _columns * _rows > int.MaxValue)
        {
            throw new NotSupportedException("The screen tile count exceeds the execution limit.");
        }

        foreach (long key in tiles)
        {
            uint x = (uint)((key % _columns) * _edge), y = (uint)((key / _columns) * _edge);
            var scissor = new ScissorRect(x, y, Math.Min(_edge, _width - x), Math.Min(_edge, _height - y));
            _local.TryGetValue(key, out List<Range>? local);
            int a = 0, b = 0;
            while (a < _common.Count || b < (local?.Count ?? 0))
            {
                Range range = b >= (local?.Count ?? 0) || (a < _common.Count && _common[a].First < local![b].First) ? _common[a++] : local![b++];
                uint begin = Math.Max(range.First, first), end = Math.Min(range.First + range.Count, first + count);
                if (begin < end)
                {
                    yield return new(scissor, begin, end - begin);
                }
            }
        }
    }

    private void Add(List<Range> ranges, uint record)
    {
        if (ranges.Count != 0 && ranges[^1].First + ranges[^1].Count == record)
        {
            ranges[^1] = ranges[^1] with { Count = ranges[^1].Count + 1 };
        }
        else
        {
            ranges.Add(new(record, 1));
            Bytes += 32;
            References++;
        }
    }

    internal readonly record struct Span(ScissorRect Scissor, uint First, uint Count);

    private readonly record struct Range(uint First, uint Count);
}
