using System.Diagnostics;

namespace Lumyte.Graphics.Drawing2D;

// Device-free jobs. A worker is always completed or paused before returning a slice.
internal sealed class DrawingPreparationQueue2D(DrawingPreparationOptions2D options, Action<Dictionary<object, long>>? accountExternal = null) : IDisposable
{
    private readonly Dictionary<Key, Entry> _entries = [];
    private readonly Dictionary<DrawList2D, List<Entry>> _contents = new(ReferenceEqualityComparer.Instance);
    private Work? _work;
    private long _use;
    private long _builds;
    private double _maximumSlice;
    private bool _disposed;

    internal DrawingPreparationProgress2D Progress { get; private set; } = new();

    public void Dispose()
    {
        if (_disposed && _entries.Count == 0 && _work is null)
        {
            return;
        }

        _disposed = true;
        DrainWork();
        List<Exception>? failures = null;
        foreach (Entry entry in _entries.Values.ToArray())
        {
            entry.Progress = new() { Error = "The preparation owner has been disposed." };
            try
            {
                Remove(entry);
            }
            catch (Exception error)
            {
                (failures ??= []).Add(error);
            }
        }

        if (failures is not null)
        {
            throw new AggregateException("Local preparation cleanup is incomplete and remains owned for retry.", failures);
        }
    }

    internal DrawingPreparationTicket2D Request(DrawList2D content, DrawingPreparationProfile2D profile)
    {
        Entry entry = Get(content, profile);
        if (entry.Requests == 0)
        {
            entry.Error = null;
        }

        entry.AddRequest();
        return new(() => entry.Progress, entry.ReleaseRequest);
    }

    internal IReadOnlyList<Entry> Demand(IEnumerable<DrawList2D> contents, IReadOnlyList<float>? minimumScales = null)
    {
        foreach (Entry entry in _entries.Values)
        {
            entry.Demanded = false;
        }

        var result = new List<Entry>();
        int contentIndex = 0;
        foreach (DrawList2D content in contents)
        {
            float scale = minimumScales?[contentIndex++] ?? 0;
            _contents.TryGetValue(content, out List<Entry>? candidates);
            Entry? chosen = candidates?.Where(entry => entry.Error is null && entry.Key.Profile.MaximumPhysicalScale >= scale)
                .OrderByDescending(entry => entry.Requests > 0).ThenByDescending(entry => entry.Prepared is not null).FirstOrDefault();
            chosen ??= Get(content, new() { MaximumPhysicalScale = MathF.Max(4, scale) });
            chosen.Demanded = true;
            chosen.Use = ++_use;
            result.Add(chosen);
        }

        if (_work is { Entry.Demanded: false, Entry.Requests: 0 } work && !result.Any(entry => ReferenceEquals(entry.Key.Content, work.Entry.Key.Content)))
        {
            DrainWork();
        }

        Refresh();
        return result;
    }

    internal async ValueTask AdvanceAsync(double milliseconds, bool complete, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        long started = Stopwatch.GetTimestamp();
        bool advanced = false;
        while (!advanced || complete || Stopwatch.GetElapsedTime(started).TotalMilliseconds < milliseconds)
        {
            advanced = true;
            if (_work is null)
            {
                Entry? next = _entries.Values.Where(entry => entry.Prepared is null && entry.Error is null && (entry.Demanded || (!complete && entry.Requests > 0)))
                    .OrderByDescending(entry => entry.Demanded).ThenBy(entry => entry.Use).FirstOrDefault();
                if (next is null)
                {
                    break;
                }

                Trim(next);
                long available = options.MaxCpuBytes - OwnedBytes();
                if (!complete)
                {
                    available -= Math.Min(1024 * 1024, options.MaxCpuBytes / 64);
                }

                if (available < 4096)
                {
                    next.PendingReason = "The local-analysis CPU reservation is exhausted; release pinned requests or raise MaxCpuBytes.";
                    break;
                }

                var budget = new DrawingPreparationBudget2D();
                budget.BeginSlice(complete ? double.MaxValue : Math.Max(.01, milliseconds - Stopwatch.GetElapsedTime(started).TotalMilliseconds));
                float scale = next.Key.Profile.MaximumPhysicalScale * MathF.Max(1, .25f / next.Key.Profile.MaximumErrorPixels);
                var settings = new DrawingContentPrecomputationOptions2D { ExpectedMaximumPhysicalScale = scale, MaxCpuBytes = available, AllowDeferredGeometry = true };
                Task<PrecomputedDrawingContent2D> task = DrawingContentCompiler2D.BuildAsync(next.Key.Content, settings, null, default, budget).AsTask();
                _work = new(next, budget, task, available);
            }
            else
            {
                _work.Budget.BeginSlice(complete ? double.MaxValue : Math.Max(.01, milliseconds - Stopwatch.GetElapsedTime(started).TotalMilliseconds));
            }

            Work work = _work;
            await Task.WhenAny(work.Task, work.Budget.Yielded).ConfigureAwait(false);

            // Cancellation is observed only after the CPU job has stopped touching its state.
            cancellationToken.ThrowIfCancellationRequested();
            if (!work.Task.IsCompleted)
            {
                break;
            }

            _work = null;
            try
            {
                PrecomputedDrawingContent2D prepared = await work.Task.ConfigureAwait(false);
                work.Entry.Prepared = prepared;
                var canvas = new Canvas2D();
                canvas.Begin();
                canvas.DrawContent(prepared);
                work.Entry.Drawing = canvas.End();
                work.Entry.PendingReason = null;
                _builds++;
            }
            catch (Exception error)
            {
                work.Entry.Error = error.Message;
            }
            finally
            {
                work.Budget.Dispose();
            }
        }

        double elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        _maximumSlice = Math.Max(_maximumSlice, elapsed);
        Refresh(elapsed);
    }

    internal void ValidateCpuBudget()
    {
        long bytes = OwnedBytes() + (_work?.Reservation ?? 0);
        if (bytes > options.MaxCpuBytes && _work is not null)
        {
            DrainWork();
            bytes = OwnedBytes();
        }

        if (bytes > options.MaxCpuBytes)
        {
            throw new DrawingBudgetExceededException2D($"Prepared CPU owners require {bytes} bytes; MaxCpuBytes is {options.MaxCpuBytes}.");
        }

        Refresh(Progress.ElapsedMilliseconds);
    }

    internal DrawingPreparationTicket2D Import(PrecomputedDrawingContent2D content, DrawingPreparationProfile2D profile)
    {
        ArgumentNullException.ThrowIfNull(content);
        Entry entry = Get(content.Content, profile);
        if (entry.Prepared is null)
        {
            if (ReferenceEquals(_work?.Entry, entry))
            {
                DrainWork();
            }

            entry.Error = null;
            entry.PendingReason = null;
            entry.Prepared = content;
            entry.Imported = true;
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.DrawContent(content);
            entry.Drawing = canvas.End();
            try
            {
                ValidateCpuBudget();
            }
            catch
            {
                entry.Prepared = null;
                entry.Drawing = null;
                throw;
            }
        }

        entry.AddRequest();
        Refresh();
        return new(() => entry.Progress, entry.ReleaseRequest);
    }

    private Entry Get(DrawList2D content, DrawingPreparationProfile2D profile)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(profile);
        options.Validate();
        profile.Validate();
        var key = new Key(content, profile);
        if (_entries.TryGetValue(key, out Entry? found))
        {
            found.Use = ++_use;
            return found;
        }

        if (_entries.Count >= options.MaxQueuedGroups)
        {
            Entry? old = _entries.Values.Where(entry => !entry.Demanded && entry.Requests == 0 && !ReferenceEquals(_work?.Entry, entry)).MinBy(entry => entry.Use);
            if (old is null)
            {
                throw new InvalidOperationException("The local preparation request limit is exhausted.");
            }

            Remove(old);
        }

        if (((long)_entries.Count + 1) * 256 > options.MaxCpuBytes)
        {
            throw new DrawingBudgetExceededException2D("The local preparation request metadata exceeds MaxCpuBytes.");
        }

        var added = new Entry(key) { Use = ++_use };
        _entries.Add(key, added);
        if (!_contents.TryGetValue(content, out List<Entry>? contents))
        {
            contents = [];
            _contents.Add(content, contents);
        }

        contents.Add(added);
        return added;
    }

    private void Trim(Entry next)
    {
        foreach (Entry entry in _entries.Values.Where(entry => !ReferenceEquals(entry, next) && !entry.Demanded && entry.Requests == 0 && !ReferenceEquals(entry, _work?.Entry)).OrderBy(entry => entry.Use).ToArray())
        {
            Remove(entry);
        }
    }

    private void Remove(Entry entry)
    {
        entry.Resources.Dispose();
        _entries.Remove(entry.Key);
        List<Entry> contents = _contents[entry.Key.Content];
        contents.Remove(entry);
        if (contents.Count == 0)
        {
            _contents.Remove(entry.Key.Content);
        }
    }

    private long OwnedBytes()
    {
        var owners = new Dictionary<object, long>(ReferenceEqualityComparer.Instance);
        foreach (Entry entry in _entries.Values)
        {
            owners.TryAdd(entry, 256);
            if (entry.Prepared is { } prepared)
            {
                foreach ((object owner, long bytes) in prepared.Owners)
                {
                    owners.TryAdd(owner, bytes);
                }
            }
        }

        accountExternal?.Invoke(owners);
        return owners.Values.Sum();
    }

    private void Refresh(double elapsed = 0)
    {
        foreach (Entry entry in _entries.Values)
        {
            entry.Progress = new() { ReadyGroups = entry.Prepared is null ? 0 : 1, PendingGroups = entry.Prepared is null && entry.Error is null ? 1 : 0, FailedGroups = entry.Error is null ? 0 : 1, CpuBytes = entry.Prepared?.EstimatedCpuBytes ?? (ReferenceEquals(_work?.Entry, entry) ? _work.Reservation : 256), Error = entry.Error ?? entry.PendingReason, Builds = entry.Prepared is null || entry.Imported ? 0 : 1 };
        }

        Progress = new() { ReadyGroups = _entries.Values.Count(entry => entry.Prepared is not null), PendingGroups = _entries.Values.Count(entry => entry.Prepared is null && entry.Error is null), FailedGroups = _entries.Values.Count(entry => entry.Error is not null), CpuBytes = OwnedBytes() + (_work?.Reservation ?? 0), Builds = _builds, ElapsedMilliseconds = elapsed, MaximumSliceMilliseconds = _maximumSlice, Error = _entries.Values.Select(entry => entry.Error ?? entry.PendingReason).FirstOrDefault(error => error is not null) };
    }

    private void DrainWork()
    {
        Work? work = _work;
        if (work is null)
        {
            return;
        }

        _work = null;
        work.Budget.Dispose();
        try
        {
            work.Task.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error)
        {
            work.Entry.Error = error.Message;
        }
    }

    internal sealed record Key(DrawList2D Content, DrawingPreparationProfile2D Profile);

    internal sealed class Entry(Key key)
    {
        private int _requests;

        internal Key Key { get; } = key;

        internal IDisposable Resources { get; } = ImageResourceRegistry2D.Retain([key.Content]);

        internal int Requests => Volatile.Read(ref _requests);

        internal bool Demanded { get; set; }

        internal bool Imported { get; set; }

        internal long Use { get; set; }

        internal string? Error { get; set; }

        internal string? PendingReason { get; set; }

        internal PrecomputedDrawingContent2D? Prepared { get; set; }

        internal DrawList2D? Drawing { get; set; }

        internal DrawingPreparationProgress2D Progress { get; set; } = new() { PendingGroups = 1 };

        internal void AddRequest() => Interlocked.Increment(ref _requests);

        internal void ReleaseRequest() => Interlocked.Decrement(ref _requests);
    }

    private sealed record Work(Entry Entry, DrawingPreparationBudget2D Budget, Task<PrecomputedDrawingContent2D> Task, long Reservation);
}
