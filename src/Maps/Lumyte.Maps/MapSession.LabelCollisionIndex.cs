namespace Lumyte.Maps;

/// <summary>Preserves ordered greedy label acceptance while bounding spatial lookup storage.</summary>
public sealed partial class MapSession
{
    private readonly LabelCollisionIndex _labelCollisions = new();

    private sealed class LabelCollisionIndex
    {
        private readonly List<LabelBox> _boxes = [];
        private readonly List<int> _seen = [];
        private readonly List<int> _large = [];
        private readonly Dictionary<(int X, int Y), List<int>> _cells = [];
        private readonly Stack<List<int>> _spare = [];
        private int _query;
        private int _links;
        private int _spareCapacity;

        internal int Count => _boxes.Count;

        internal void Clear()
        {
            foreach (List<int> cell in _cells.Values)
            {
                cell.Clear();
                if (_spareCapacity + cell.Capacity <= 65536)
                {
                    _spare.Push(cell);
                    _spareCapacity += cell.Capacity;
                }
            }

            _cells.Clear();
            _boxes.Clear();
            _seen.Clear();
            _large.Clear();
            _query = 0;
            _links = 0;
        }

        internal void Add(LabelBox box)
        {
            int index = _boxes.Count;
            _boxes.Add(box);
            _seen.Add(0);
            if (!Cells(box, out int x0, out int y0, out int x1, out int y1)
                || _cells.Count + (((long)x1 - x0 + 1) * ((long)y1 - y0 + 1)) > 8192
                || _links + (((long)x1 - x0 + 1) * ((long)y1 - y0 + 1)) > 65536)
            {
                _large.Add(index);
                return;
            }

            for (long y = y0; y <= y1; y++)
            {
                for (long x = x0; x <= x1; x++)
                {
                    var key = ((int)x, (int)y);
                    if (!_cells.TryGetValue(key, out List<int>? cell))
                    {
                        if (_spare.TryPop(out List<int>? reused))
                        {
                            cell = reused;
                            _spareCapacity -= cell.Capacity;
                        }
                        else
                        {
                            cell = [];
                        }

                        _cells.Add(key, cell);
                    }

                    cell.Add(index);
                    _links++;
                }
            }
        }

        internal bool Intersects(LabelBox box)
        {
            if (!Cells(box, out int x0, out int y0, out int x1, out int y1))
            {
                foreach (LabelBox other in _boxes)
                {
                    if (Overlaps(box, other))
                    {
                        return true;
                    }
                }

                return false;
            }

            if (_query == int.MaxValue)
            {
                for (int index = 0; index < _seen.Count; index++)
                {
                    _seen[index] = 0;
                }

                _query = 0;
            }

            _query++;
            foreach (int index in _large)
            {
                if (Overlaps(box, _boxes[index]))
                {
                    return true;
                }
            }

            for (long y = y0; y <= y1; y++)
            {
                for (long x = x0; x <= x1; x++)
                {
                    if (!_cells.TryGetValue(((int)x, (int)y), out List<int>? cell))
                    {
                        continue;
                    }

                    foreach (int index in cell)
                    {
                        if (_seen[index] == _query)
                        {
                            continue;
                        }

                        _seen[index] = _query;
                        if (Overlaps(box, _boxes[index]))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private static bool Overlaps(LabelBox a, LabelBox b)
            => a.Left < b.Right && a.Right > b.Left && a.Top < b.Bottom && a.Bottom > b.Top;

        private static bool Cells(LabelBox box, out int x0, out int y0, out int x1, out int y1)
        {
            x0 = y0 = x1 = y1 = 0;
            double left = Math.Floor(box.Left / 64), right = Math.Floor(box.Right / 64);
            double top = Math.Floor(box.Top / 64), bottom = Math.Floor(box.Bottom / 64);
            if (!double.IsFinite(left) || !double.IsFinite(right) || !double.IsFinite(top) || !double.IsFinite(bottom)
                || left < int.MinValue || right > int.MaxValue || top < int.MinValue || bottom > int.MaxValue
                || right < left || bottom < top || right - left >= 64 || bottom - top >= 64 || ((right - left + 1) * (bottom - top + 1)) > 1024)
            {
                return false;
            }

            x0 = (int)left;
            y0 = (int)top;
            x1 = (int)right;
            y1 = (int)bottom;
            return true;
        }
    }
}
