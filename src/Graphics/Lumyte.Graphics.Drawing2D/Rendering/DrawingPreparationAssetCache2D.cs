namespace Lumyte.Graphics.Drawing2D;

// One owner for a CPU definition, its derived plans, preparation task and GPU buffers.
// Display slots borrow entries; removing a display slot does not dispose an entry.
internal sealed class DrawingPreparationAssetCache2D(long cpuLimit, long gpuLimit, int entryLimit)
{
    private readonly List<Entry> _entries = [];
    private readonly Dictionary<DrawingPreparationGroup2D.Identity, List<Entry>> _byKey = [];
    private readonly Dictionary<DrawList2D, List<Entry>> _byContent = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<object, (int References, long Bytes)> _owners = new(ReferenceEqualityComparer.Instance);
    private long _inputBytes;
    private long _clock;

    internal IReadOnlyList<Entry> Entries => _entries;

    internal long CpuBytes => _inputBytes + (_owners.Count * 64L) + _entries.Sum(entry => entry.CpuBytes);

    internal long GpuBytes => _entries.Sum(entry => entry.GpuBytes);

    internal int Evictions { get; private set; }

    internal int Reuses { get; private set; }

    internal Entry? FindExact(DrawingPreparationGroup2D request)
    {
        Entry? entry = Candidates(request).Where(entry => entry.Ready && entry.Request.MatchesVisual(request)).MaxBy(entry => entry.LastUse);
        if (entry is not null)
        {
            Reuses++;
            Touch(entry);
        }

        return entry;
    }

    internal Entry? FindFallback(DrawingPreparationGroup2D request)
        => Candidates(request).Where(entry => entry.Ready && entry.Request.CanReproject).MaxBy(entry => entry.LastUse);

    internal Entry? FindPending(DrawingPreparationGroup2D request)
        => Candidates(request).FirstOrDefault(entry => !entry.Ready);

    internal void Touch(Entry entry) => entry.LastUse = ++_clock;

    internal async Task<bool> AddAsync(Entry entry, IReadOnlySet<Entry> pinned)
    {
        if (!await TrimAsync(pinned, entry.CpuBytes, entry.GpuBytes, 1, entry.Owners).ConfigureAwait(false))
        {
            return false;
        }

        _entries.Add(entry);
        if (!_byKey.TryGetValue(entry.Request.Key, out List<Entry>? versions))
        {
            _byKey.Add(entry.Request.Key, versions = []);
        }

        versions.Add(entry);
        if (Content(entry.Request) is { } content)
        {
            if (!_byContent.TryGetValue(content, out List<Entry>? aliases))
            {
                _byContent.Add(content, aliases = []);
            }

            aliases.Add(entry);
        }

        foreach ((object owner, long bytes) in entry.Owners)
        {
            if (_owners.TryGetValue(owner, out (int References, long Bytes) previous))
            {
                long charge = Math.Max(bytes, previous.Bytes);
                _inputBytes += charge - previous.Bytes;
                _owners[owner] = (previous.References + 1, charge);
            }
            else
            {
                _owners.Add(owner, (1, bytes));
                _inputBytes += bytes;
            }
        }

        Touch(entry);
        return true;
    }

    internal async Task<bool> TrimAsync(IReadOnlySet<Entry> pinned, long extraCpu = 0, long extraGpu = 0, int extraEntries = 0, IReadOnlyDictionary<object, long>? extraOwners = null)
    {
        while (CpuBytes + extraCpu + (extraOwners?.Sum(pair => _owners.TryGetValue(pair.Key, out (int References, long Bytes) previous) ? Math.Max(0, pair.Value - previous.Bytes) : pair.Value + 64) ?? 0) > cpuLimit
            || GpuBytes + extraGpu > gpuLimit || _entries.Count + extraEntries > entryLimit)
        {
            Entry? oldest = _entries.Where(entry => !pinned.Contains(entry)).MinBy(entry => entry.LastUse);
            if (oldest is null)
            {
                return false;
            }

            await RemoveAsync(oldest).ConfigureAwait(false);
            Evictions++;
        }

        return true;
    }

    internal async Task ClearAsync()
    {
        foreach (Entry entry in _entries.ToArray())
        {
            await RemoveAsync(entry).ConfigureAwait(false);
        }
    }

    internal async Task RemoveAsync(Entry entry)
    {
        entry.Budget?.Dispose();
        try
        {
            if (entry.Operation is not null)
            {
                await entry.Operation.ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            // The entry owns failed and cancelled preparation until its task actually exits.
        }

        entry.Renderer.Dispose();
        _entries.Remove(entry);
        List<Entry> versions = _byKey[entry.Request.Key];
        versions.Remove(entry);
        if (versions.Count == 0)
        {
            _byKey.Remove(entry.Request.Key);
        }

        if (Content(entry.Request) is { } content)
        {
            List<Entry> aliases = _byContent[content];
            aliases.Remove(entry);
            if (aliases.Count == 0)
            {
                _byContent.Remove(content);
            }
        }

        foreach (object owner in entry.Owners.Keys)
        {
            (int references, long bytes) = _owners[owner];
            if (references == 1)
            {
                _owners.Remove(owner);
                _inputBytes -= bytes;
            }
            else
            {
                _owners[owner] = (references - 1, bytes);
            }
        }
    }

    private static DrawList2D? Content(DrawingPreparationGroup2D request)
        => request.Commands.Length == 1 && request.Commands[0] is ContentReferenceCommand2D { Instances.Count: 1 } reference ? reference.Instances[0].Content : null;

    private IEnumerable<Entry> Candidates(DrawingPreparationGroup2D request)
    {
        if (_byKey.TryGetValue(request.Key, out List<Entry>? entries))
        {
            foreach (Entry entry in entries)
            {
                yield return entry;
            }
        }

        if (Content(request) is { } content && _byContent.TryGetValue(content, out List<Entry>? aliases))
        {
            foreach (Entry entry in aliases)
            {
                if (!entry.Request.Key.Equals(request.Key))
                {
                    yield return entry;
                }
            }
        }
    }

    internal sealed class Entry(FillMethodRenderer2D renderer, DrawingPreparationGroup2D request)
    {
        private long _derivedCpuBytes = renderer.ProgressiveCpuBytes;

        internal FillMethodRenderer2D Renderer { get; } = renderer;

        internal DrawingPreparationGroup2D Request { get; } = request;

        internal Dictionary<object, long> Owners { get; } = DrawingPreparationOwnership2D.Capture(request.Drawing);

        internal DrawingPreparationBudget2D? Budget { get; set; }

        internal Task? Operation { get; set; }

        internal bool Ready { get; set; }

        internal long LastUse { get; set; }

        internal long CpuBytes => _derivedCpuBytes + (Owners.Count * 64L) + 512;

        internal long GpuBytes { get; private set; } = renderer.ProgressiveResidentBytes;

        internal void Refresh()
        {
            _derivedCpuBytes = Renderer.ProgressiveCpuBytes;
            GpuBytes = Renderer.ProgressiveResidentBytes;
        }
    }
}
