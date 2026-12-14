using System.Numerics;

namespace Lumyte.Graphics.Drawing2D;

// Translation-independent geometry and a conservative Y interval hierarchy.
// No coverage or final pixels are retained. Linear transforms remain exact keys.
internal sealed class ScanlineGeometryCache2D(bool incremental = true, long byteLimit = 128 * 1024 * 1024, int vectorLimit = 2 * 1024 * 1024)
{
    internal const int RowBlockSize = 32;
    private readonly Dictionary<(Path2D Path, Matrix3x2 Linear), Entry> _paths = [];
    private readonly HashSet<Entry> _entries = [];
    private readonly Dictionary<(ulong Hash, Matrix3x2 Linear), List<Entry>> _contents = [];
    private long _clock;
    private long _bytes;

    internal List<Vector4> Data { get; } = [];

    internal long Bytes => _bytes;

    internal int Hits { get; private set; }

    internal int Builds { get; private set; }

    internal int RowHits { get; private set; }

    internal int RowBuilds { get; private set; }

    internal int PlanHits { get; private set; }

    internal int PlanBuilds { get; private set; }

    internal int Evictions { get; private set; }

    internal int Compactions { get; private set; }

    internal bool BeginFrame(IReadOnlySet<(Path2D Path, Matrix3x2 Linear)>? active = null)
    {
        Hits = Builds = 0;
        RowHits = RowBuilds = PlanHits = PlanBuilds = 0;
        Evictions = Compactions = 0;
        if (_bytes <= byteLimit && Data.Count <= vectorLimit)
        {
            return false;
        }

        if (!incremental)
        {
            _paths.Clear();
            _contents.Clear();
            _entries.Clear();
            Data.Clear();
            _bytes = 0;
            return true;
        }

        HashSet<Entry>? needed = active is null ? null : active.Where(_paths.ContainsKey).Select(key => _paths[key]).ToHashSet();
        long bytes = _bytes;
        int vectors = Data.Count;
        foreach (Entry entry in _entries.OrderBy(entry => needed?.Contains(entry) == true).ThenBy(entry => entry.LastUse).ToArray())
        {
            bool inactive = needed is not null && !needed.Contains(entry);
            if (!inactive && bytes <= byteLimit * 3 / 4 && vectors <= vectorLimit * 3 / 4)
            {
                break;
            }

            foreach (Path2D path in entry.Aliases)
            {
                _paths.Remove((path, entry.Linear));
            }

            _entries.Remove(entry);
            bytes -= entry.Bytes;
            vectors -= entry.VectorCount;
            Evictions++;
        }

        foreach ((ulong Hash, Matrix3x2 Linear) key in _contents.Keys.ToArray())
        {
            _contents[key].RemoveAll(entry => !_entries.Contains(entry));
            if (_contents[key].Count == 0)
            {
                _contents.Remove(key);
            }
        }

        Vector4[] previous = Data.ToArray();
        Data.Clear();
        foreach (Entry entry in _entries)
        {
            entry.Repack(previous);
        }

        _bytes = _entries.Sum(entry => entry.Bytes);
        Compactions++;
        return true;
    }

    internal Row? GetRow(Entry entry, int y, float translation, List<uint> scratch, int expectedRows = 0)
    {
        double local = y - Math.Floor(translation);
        if (Math.Abs(translation) >= 8192 || Math.Abs(local) >= 8192)
        {
            return null;
        }

        int row = (int)local;
        if (entry.Rows.TryGetValue(row, out Row cached))
        {
            RowHits++;
            return cached;
        }

        scratch.Clear();

        // Union of every fractional translation in [0,1), plus a roundoff guard.
        // The shader still tests the actual translated edge at each sample.
        entry.Candidates(row - 1.01f, row + 1.01f, 0, scratch);
        if (scratch.Count > 2048)
        {
            return null;
        }

        int vectors = (scratch.Count + 3) / 4;
        long bytes = (vectors * 16L) + 64;
        if (_bytes + bytes > 256 * 1024 * 1024 || Data.Count + vectors > 8 * 1024 * 1024)
        {
            return null;
        }

        var result = new Row(Data.Count * 4, scratch.Count);
        for (int index = 0; index < scratch.Count; index += 4)
        {
            Data.Add(new(BitConverter.UInt32BitsToSingle(scratch[index]), BitConverter.UInt32BitsToSingle(index + 1 < scratch.Count ? scratch[index + 1] : 0), BitConverter.UInt32BitsToSingle(index + 2 < scratch.Count ? scratch[index + 2] : 0), BitConverter.UInt32BitsToSingle(index + 3 < scratch.Count ? scratch[index + 3] : 0)));
        }

        // Reserve only the first visible block, after a row has been admitted.
        if (entry.Rows.Count == 0 && expectedRows > 0)
        {
            entry.Rows.EnsureCapacity(Math.Min(expectedRows, RowBlockSize));
        }

        entry.Rows.Add(row, result);
        AddBytes(entry, bytes);
        entry.VectorCount += vectors;
        RowBuilds++;
        return result;
    }

    internal RowBlock? GetBlock(Entry entry, int block, List<uint> scratch)
    {
        if (entry.Blocks.TryGetValue(block, out RowBlock? cached))
        {
            if (cached is not null)
            {
                PlanHits++;
            }

            return cached;
        }

        // Only the newly exposed fixed-size block is analyzed. Existing blocks never move.
        int first = Math.Max(block * RowBlockSize, (int)Math.Max(-8191, Math.Floor(entry.Low.Y) - 1));
        int end = Math.Min((block + 1) * RowBlockSize, (int)Math.Min(8192, Math.Ceiling(entry.High.Y) + 1));
        if (end <= first || _bytes + 4096 > 256 * 1024 * 1024 || Data.Count + 32 > 8 * 1024 * 1024)
        {
            return null;
        }

        var rows = new List<(int Y, Row Row)>[12];
        for (int y = first; y < end; y++)
        {
            if (GetRow(entry, y, 0, scratch, end - first) is not { } row)
            {
                if (_bytes + 64 <= 256 * 1024 * 1024)
                {
                    entry.Blocks.Add(block, null);
                    AddBytes(entry, 64);
                    entry.BlockBytes += 64;
                }

                return null;
            }

            int bucket = BitOperations.Log2(BitOperations.RoundUpToPowerOf2((uint)Math.Max(1, row.Count)));
            (rows[bucket] ??= []).Add((y, row));
        }

        // Candidate generation above can grow Data; reserve the task templates afterwards.
        long charge = 2048L + ((end - first) * 32L);
        if (_bytes + charge > 256 * 1024 * 1024 || Data.Count + (end - first) > 8 * 1024 * 1024)
        {
            return null;
        }

        var groups = new RowGroup?[12];
        for (int bucket = 0; bucket < groups.Length; bucket++)
        {
            if (rows[bucket] is not { } selected)
            {
                continue;
            }

            int offset = Data.Count;
            int[] ys = new int[selected.Count];
            int[] prefix = new int[selected.Count + 1];
            for (int index = 0; index < selected.Count; index++)
            {
                (int y, Row row) = selected[index];
                ys[index] = y;
                prefix[index + 1] = prefix[index] + row.Count;
                Data.Add(new(0, BitConverter.Int32BitsToSingle(y), BitConverter.Int32BitsToSingle(row.First | int.MinValue), BitConverter.Int32BitsToSingle(row.Count)));
            }

            groups[bucket] = new(offset, ys, prefix);
        }

        var result = new RowBlock(groups);
        entry.Blocks.Add(block, result);
        AddBytes(entry, charge);
        entry.BlockBytes += charge;
        entry.VectorCount += end - first;
        PlanBuilds++;
        return result;
    }

    internal Entry Get(Path2D path, Matrix3x2 linear, PrecomputedDrawingContent2D? precomputation = null)
    {
        linear.Translation = Vector2.Zero;
        if (_paths.TryGetValue((path, linear), out Entry? existing))
        {
            existing.LastUse = ++_clock;
            Hits++;
            return existing;
        }

        if (precomputation?.Find(path, linear) is { } prepared)
        {
            // A supplied immutable shape identity needs no segment fingerprint or bounds rescan.
            const long Charge = 512;
            if (_bytes + Charge > 256 * 1024 * 1024)
            {
                throw new NotSupportedException("GPU scanline geometry exceeds the bounded retained geometry budget.");
            }

            Vector4 bounds = prepared.Bounds;
            var minimum = new Vector2(float.PositiveInfinity);
            var maximum = new Vector2(float.NegativeInfinity);
            foreach (Vector2 corner in new Vector2[] { new(bounds.X, bounds.Y), new(bounds.Z, bounds.Y), new(bounds.X, bounds.W), new(bounds.Z, bounds.W) })
            {
                var point = Vector2.Transform(corner, linear);
                minimum = Vector2.Min(minimum, point);
                maximum = Vector2.Max(maximum, point);
            }

            var result = new Entry(this, path, linear, minimum, maximum, prepared);
            Remember(path, linear, result);
            AddBytes(result, Charge);
            return result;
        }

        ulong hash = 14695981039346656037;
        foreach (PathSegment2D segment in path.Segments)
        {
            hash = unchecked((hash ^ (uint)segment.Verb) * 1099511628211);
            Add(segment.P0);
            Add(segment.P1);
            Add(segment.P2);
        }

        (ulong, Matrix3x2) key = (hash, linear);
        if (_contents.TryGetValue(key, out List<Entry>? matches))
        {
            foreach (Entry entry in matches)
            {
                if (path.Segments.SequenceEqual(entry.Path.Segments))
                {
                    Remember(path, linear, entry);
                    Hits++;
                    return entry;
                }
            }
        }
        else
        {
            _contents.Add(key, matches = []);
        }

        long bytes = 512L + (path.Segments.Count * 32L);
        if (_bytes + bytes > 256 * 1024 * 1024)
        {
            throw new NotSupportedException("GPU scanline geometry exceeds the bounded retained geometry budget.");
        }

        Vector2 low = new(float.PositiveInfinity), high = new(float.NegativeInfinity);
        foreach (PathSegment2D segment in path.Segments)
        {
            int controls = segment.Verb == PathVerb2D.Close ? 0 : segment.Verb == PathVerb2D.Cubic ? 3 : segment.Verb == PathVerb2D.Quadratic ? 2 : 1;
            for (int index = 0; index < controls; index++)
            {
                var point = Vector2.Transform(index == 0 ? segment.P0 : index == 1 ? segment.P1 : segment.P2, linear);
                low = Vector2.Min(low, point);
                high = Vector2.Max(high, point);
            }
        }

        var created = new Entry(this, path, linear, low, high, precomputation?.Find(path, linear));
        AddBytes(created, bytes);
        matches.Add(created);
        Remember(path, linear, created);
        return created;

        void Add(Vector2 point)
        {
            hash = unchecked((hash ^ BitConverter.SingleToUInt32Bits(point.X)) * 1099511628211);
            hash = unchecked((hash ^ BitConverter.SingleToUInt32Bits(point.Y)) * 1099511628211);
        }
    }

    private void Remember(Path2D path, Matrix3x2 linear, Entry entry)
    {
        _paths.Add((path, linear), entry);
        entry.Aliases.Add(path);
        entry.LastUse = ++_clock;
        _entries.Add(entry);
        AddBytes(entry, 64);
    }

    private void AddBytes(Entry entry, long bytes)
    {
        _bytes += bytes;
        entry.Bytes += bytes;
    }

    internal readonly record struct Row(int First, int Count);

    internal sealed class Entry
    {
        private readonly ScanlineGeometryCache2D _owner;
        private readonly Matrix3x2 _linear;
        private readonly PrecomputedPath2D? _prepared;
        private readonly List<Node> _nodes = [];
        private int[]? _indices;
        private Vector4[]? _edges;
        private int _first;

        internal Entry(ScanlineGeometryCache2D owner, Path2D path, Matrix3x2 linear, Vector2 low, Vector2 high, PrecomputedPath2D? prepared)
        {
            (_owner, Path, _linear, Low, High, _prepared) = (owner, path, linear, low, high, prepared);
        }

        internal long Bytes { get; set; }

        internal long BlockBytes { get; set; }

        internal int VectorCount { get; set; }

        internal long LastUse { get; set; }

        internal Matrix3x2 Linear => _linear;

        internal List<Path2D> Aliases { get; } = [];

        internal Path2D Path { get; }

        internal Vector4[] Edges
        {
            get
            {
                EnsureGeometry();
                return _edges!;
            }
        }

        internal int First
        {
            get
            {
                EnsureGeometry();
                return _first;
            }
        }

        internal Vector2 Low { get; }

        internal Vector2 High { get; }

        internal Dictionary<int, Row> Rows { get; } = [];

        internal Dictionary<int, RowBlock?> Blocks { get; } = [];

        internal void Candidates(float low, float high, float translation, List<uint> output)
        {
            if (_prepared is not null)
            {
                EnsureGeometry();
                _prepared.Candidates(low, high, translation, _linear, _first, output);
                return;
            }

            if (_indices is null)
            {
                BuildIndex();
            }

            if (_nodes.Count != 0)
            {
                Query(0);
            }

            void Query(int index)
            {
                Node node = _nodes[index];
                if (node.High + translation <= low || node.Low + translation >= high)
                {
                    return;
                }

                if (node.Count == 0)
                {
                    Query(index + 1);
                    Query(node.Right);
                    return;
                }

                for (int offset = node.First; offset < node.First + node.Count; offset++)
                {
                    int edgeIndex = _indices![offset];
                    Vector4 edge = _edges![edgeIndex];
                    if (edge.Y + translation != edge.W + translation && MathF.Max(edge.Y, edge.W) + translation > low && MathF.Min(edge.Y, edge.W) + translation < high)
                    {
                        output.Add((uint)(_first + edgeIndex));
                    }
                }
            }
        }

        internal void Repack(Vector4[] previous)
        {
            int delta = _owner.Data.Count - _first;
            _first = _owner.Data.Count;
            if (_edges is not null)
            {
                _owner.Data.AddRange(_edges);
            }

            VectorCount = _edges?.Length ?? 0;
            foreach ((int y, Row row) in Rows)
            {
                int first = _owner.Data.Count * 4;
                for (int index = 0; index < row.Count; index += 4)
                {
                    Vector4 old = previous[(row.First / 4) + (index / 4)];
                    _owner.Data.Add(new(
                        Move(old.X),
                        index + 1 < row.Count ? Move(old.Y) : 0,
                        index + 2 < row.Count ? Move(old.Z) : 0,
                        index + 3 < row.Count ? Move(old.W) : 0));
                    VectorCount++;
                }

                Rows[y] = new(first, row.Count);
            }

            // Experimental block templates reference row addresses; rebuild only templates.
            Blocks.Clear();
            Bytes -= BlockBytes;
            BlockBytes = 0;

            float Move(float value) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value) + delta);
        }

        // Index each nonhorizontal edge once. Keep the sort out of the row
        // query so its delegate does not capture state for every scanline.
        private void BuildIndex()
        {
            Vector4[] edges = Edges;
            int count = 0;
            foreach (Vector4 edge in edges)
            {
                if (edge.Y != edge.W)
                {
                    count++;
                }
            }

            if (count == 0)
            {
                _indices = [];
                return;
            }

            _indices = new int[count];
            int next = 0;
            for (int index = 0; index < edges.Length; index++)
            {
                if (edges[index].Y != edges[index].W)
                {
                    _indices[next++] = index;
                }
            }

            Array.Sort(_indices, CompareEdges);
            Build(0, count);
        }

        private int CompareEdges(int left, int right)
        {
            Vector4 a = _edges![left], b = _edges[right];
            return MathF.Min(a.Y, a.W).CompareTo(MathF.Min(b.Y, b.W));
        }

        private int Build(int first, int count)
        {
            int result = _nodes.Count;
            _nodes.Add(default);
            if (count > 8)
            {
                int middle = count / 2;
                int left = Build(first, middle);
                int right = Build(first + middle, count - middle);
                _nodes[result] = new(MathF.Min(_nodes[left].Low, _nodes[right].Low), MathF.Max(_nodes[left].High, _nodes[right].High), 0, 0, right);
            }
            else
            {
                float low = float.PositiveInfinity, high = float.NegativeInfinity;
                for (int index = first; index < first + count; index++)
                {
                    Vector4 edge = _edges![_indices![index]];
                    low = MathF.Min(low, MathF.Min(edge.Y, edge.W));
                    high = MathF.Max(high, MathF.Max(edge.Y, edge.W));
                }

                _nodes[result] = new(low, high, first, count, 0);
            }

            return result;
        }

        private void EnsureGeometry()
        {
            if (_edges is not null)
            {
                return;
            }

            Vector4[] edges;
            if (_prepared is not null)
            {
                edges = new Vector4[_prepared.Edges.Length];
                for (int index = 0; index < edges.Length; index++)
                {
                    Vector4 local = _prepared.Edges[index];
                    var a = Vector2.Transform(new(local.X, local.Y), _linear);
                    var b = Vector2.Transform(new(local.Z, local.W), _linear);
                    edges[index] = new(a, b.X, b.Y);
                }
            }
            else
            {
                edges = FillExperimentGeometry2D.Edges(Path, _linear);
            }

            long bytes = edges.Length * 64L;
            if (_owner._bytes + bytes > 256 * 1024 * 1024 || _owner.Data.Count + edges.Length > 8 * 1024 * 1024)
            {
                throw new NotSupportedException("GPU scanline geometry exceeds the bounded retained geometry budget.");
            }

            _first = _owner.Data.Count;
            _owner.Data.AddRange(edges);
            _owner.AddBytes(this, bytes);
            VectorCount += edges.Length;
            _owner.Builds++;
            _edges = edges;
        }

        private readonly record struct Node(float Low, float High, int First, int Count, int Right);
    }

    internal sealed record RowBlock(RowGroup?[] Groups);

    internal sealed record RowGroup(int First, int[] Ys, int[] Prefix)
    {
        internal int LowerBound(int y)
        {
            int index = Array.BinarySearch(Ys, y);
            return index >= 0 ? index : ~index;
        }
    }
}
