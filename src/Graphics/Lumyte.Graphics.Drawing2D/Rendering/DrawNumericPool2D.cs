using System.Numerics;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

// Only confirmed immutable payloads may be shared. Upload storage never changes while leased.
internal sealed class DrawNumericPool2D(IGraphicDevice device, long budget) : IDisposable
{
    private readonly List<Entry> _idle = [];
    private readonly List<Entry> _retiring = [];
    private readonly Dictionary<ulong, List<Entry>> _resident = [];
    private readonly Dictionary<ulong, List<Entry>> _prefixes = [];
    private readonly object _gate = new();
    private long _idleBytes;
    private bool _disposed;

    internal long Hits { get; private set; }

    internal long ReusedUploadBytes { get; private set; }

    internal long IdleBytes
    {
        get
        {
            lock (_gate)
            {
                return _idleBytes;
            }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            Trim(0);
            _resident.Clear();
            _prefixes.Clear();
        }
    }

    internal void AccountIdleCpuMemory(Dictionary<object, long> owners)
    {
        lock (_gate)
        {
            foreach (Entry entry in _idle)
            {
                owners.TryAdd(entry.Payload, entry.Payload.LongLength * 16);
            }
        }
    }

    internal Lease Rent(ReadOnlySpan<Vector4> payload)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ReadOnlySpan<Vector4> values = payload.IsEmpty ? [Vector4.Zero] : payload;
            ulong hash = Hash(values);
            if (_resident.TryGetValue(hash, out List<Entry>? matches))
            {
                foreach (Entry found in matches)
                {
                    if (!found.Discard && MemoryMarshal.AsBytes(values).SequenceEqual(MemoryMarshal.AsBytes(found.Payload.AsSpan())))
                    {
                        if (found.Users == 0)
                        {
                            _idle.Remove(found);
                            _idleBytes -= found.Bytes;
                        }

                        found.Users++;
                        Hits++;
                        ReusedUploadBytes += values.Length * 16L;
                        return new(this, found);
                    }
                }
            }

            Lease? source = null;
            Entry? best = null;
            int prefixCount = 0;
            ulong prefixHash = Hash(values[..Math.Min(16, values.Length)]);
            if (values.Length >= 16 && _prefixes.TryGetValue(prefixHash, out List<Entry>? prefixes))
            {
                for (int candidateIndex = prefixes.Count - 1; candidateIndex >= Math.Max(0, prefixes.Count - 4); candidateIndex--)
                {
                    Entry candidate = prefixes[candidateIndex];
                    if (candidate.Discard)
                    {
                        continue;
                    }

                    int maximum = Math.Min(values.Length, candidate.Payload.Length), common = 0;
                    while (common < maximum && MemoryMarshal.AsBytes(values.Slice(common, 1)).SequenceEqual(MemoryMarshal.AsBytes(candidate.Payload.AsSpan(common, 1))))
                    {
                        common++;
                    }

                    if (common >= 16 && common > prefixCount)
                    {
                        best = candidate;
                        prefixCount = common;
                    }
                }
            }

            if (best is not null)
            {
                if (best.Users == 0)
                {
                    _idle.Remove(best);
                    _idleBytes -= best.Bytes;
                }

                best.Users++;
                source = new(this, best);
            }

            try
            {
                // A discarded preparation never reached a command buffer. Its capacity
                // can be reused, but no byte has been published as resident content.
                Entry? reusable = null;
                for (int index = 0; index < _idle.Count; index++)
                {
                    Entry candidate = _idle[index];
                    if (!candidate.Resident && candidate.Payload.Length == values.Length)
                    {
                        _idle.RemoveAt(index);
                        _idleBytes -= candidate.Bytes;
                        values.CopyTo(candidate.Payload);
                        candidate.Hash = hash;
                        candidate.Users = 1;
                        candidate.AllowCapacityReuse = false;
                        reusable = candidate;
                        break;
                    }
                }

                Entry entry = reusable ?? new Entry(device, values.ToArray(), hash);
                entry.PrefixSource = source;
                entry.PrefixCount = prefixCount;
                entry.PrefixHash = prefixHash;
                if (source is not null)
                {
                    Hits++;
                    ReusedUploadBytes += prefixCount * 16L;
                }

                return new(this, entry);
            }
            catch
            {
                source?.Dispose();
                throw;
            }
        }
    }

    internal void Trim(long maximum)
    {
        lock (_gate)
        {
            foreach (Entry pending in _retiring.ToArray())
            {
                Discard(pending);
            }

            while (_idle.Count != 0 && _idleBytes > maximum)
            {
                Entry entry = _idle[^1];
                _idleBytes -= entry.Bytes;
                _idle.RemoveAt(_idle.Count - 1);
                Discard(entry);
            }
        }
    }

    private static ulong Hash(ReadOnlySpan<Vector4> values)
    {
        ulong hash = 14695981039346656037;
        foreach (uint value in MemoryMarshal.Cast<Vector4, uint>(values))
        {
            hash = unchecked((hash ^ value) * 1099511628211);
        }

        return hash;
    }

    private void Confirm(Entry entry)
    {
        lock (_gate)
        {
            if (_disposed || entry.Discard || entry.Resident)
            {
                return;
            }

            entry.PrefixSource?.Dispose();
            entry.PrefixSource = null;
            entry.Resident = true;
            if (entry.Payload.Length >= 16)
            {
                ulong prefixHash = Hash(entry.Payload.AsSpan(0, 16));
                entry.PrefixHash = prefixHash;
                if (!_prefixes.TryGetValue(prefixHash, out List<Entry>? prefixes))
                {
                    prefixes = [];
                    _prefixes.Add(prefixHash, prefixes);
                }

                prefixes.Add(entry);
            }

            if (!_resident.TryGetValue(entry.Hash, out List<Entry>? matches))
            {
                matches = [];
                _resident.Add(entry.Hash, matches);
            }

            matches.Add(entry);
        }
    }

    private void Return(Entry entry)
    {
        lock (_gate)
        {
            if (--entry.Users != 0)
            {
                return;
            }

            bool keep = entry.Resident || (entry.AllowCapacityReuse && entry.PrefixSource is null && !entry.Upload.IsMapped);
            if (!_disposed && keep && !entry.Discard && device.Status == GraphicsDeviceStatus.Ready && _idle.Count < 3 && entry.Bytes <= Math.Min(8 * 1024 * 1024, budget) - _idleBytes)
            {
                _idle.Add(entry);
                _idleBytes += entry.Bytes;
                return;
            }

            Discard(entry);
        }
    }

    private void Discard(Entry entry)
    {
        if (!_retiring.Contains(entry))
        {
            _retiring.Add(entry);
        }

        entry.Discard = true;
        if (_resident.TryGetValue(entry.Hash, out List<Entry>? matches))
        {
            matches.Remove(entry);
            if (matches.Count == 0)
            {
                _resident.Remove(entry.Hash);
            }
        }

        if (_prefixes.TryGetValue(entry.PrefixHash, out List<Entry>? prefixes))
        {
            prefixes.Remove(entry);
            if (prefixes.Count == 0)
            {
                _prefixes.Remove(entry.PrefixHash);
            }
        }

        entry.Dispose();
        _retiring.Remove(entry);
    }

    internal sealed class Lease(DrawNumericPool2D owner, Entry entry) : IDisposable
    {
        private bool _returned;

        internal IGraphicsBuffer<Vector4> Upload => entry.Upload;

        internal IGraphicsBuffer<Vector4> Data => entry.Data;

        internal bool Resident => entry.Resident;

        internal object MemoryOwner => entry;

        internal long Bytes => entry.Bytes;

        internal Lease? PrefixSource => entry.PrefixSource;

        internal int PrefixCount => entry.PrefixCount;

        public void Dispose()
        {
            if (!_returned)
            {
                _returned = true;
                owner.Return(entry);
            }
        }

        internal void AccountMemory(Dictionary<object, long> owners)
        {
            owners.TryAdd(entry, entry.Bytes);
            entry.PrefixSource?.AccountMemory(owners);
        }

        internal void AccountCpuMemory(Dictionary<object, long> owners)
        {
            owners.TryAdd(entry.Payload, entry.Payload.LongLength * 16);
            entry.PrefixSource?.AccountCpuMemory(owners);
        }

        internal void AllowCapacityReuse()
        {
            if (!_returned && !entry.Resident)
            {
                entry.AllowCapacityReuse = true;
            }
        }

        internal void ConfirmCompleted()
        {
            if (!_returned)
            {
                owner.Confirm(entry);
            }
        }
    }

    internal sealed class Entry : IDisposable
    {
        private readonly List<IDisposable> _owned = [];

        internal Entry(IGraphicDevice device, Vector4[] payload, ulong hash)
        {
            Payload = payload;
            Hash = hash;
            try
            {
                Upload = device.CreateBuffer<Vector4>(new() { Count = (ulong)payload.Length, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
                _owned.Add(Upload);
                Data = device.CreateBuffer<Vector4>(new() { Count = (ulong)payload.Length, Usage = BufferUsage.CopyDestination | BufferUsage.CopySource | BufferUsage.ShaderRead });
                _owned.Add(Data);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal Vector4[] Payload { get; }

        internal ulong Hash { get; set; }

        internal bool AllowCapacityReuse { get; set; }

        internal int Users { get; set; } = 1;

        internal bool Resident { get; set; }

        internal Lease? PrefixSource { get; set; }

        internal int PrefixCount { get; set; }

        internal ulong PrefixHash { get; set; }

        internal long Bytes => checked((long)Payload.Length * 48);

        internal IGraphicsBuffer<Vector4> Upload { get; }

        internal IGraphicsBuffer<Vector4> Data { get; }

        internal bool Discard { get; set; }

        public void Dispose()
        {
            while (_owned.Count != 0)
            {
                _owned[^1].Dispose();
                _owned.RemoveAt(_owned.Count - 1);
            }

            PrefixSource?.Dispose();
            PrefixSource = null;
        }
    }
}
