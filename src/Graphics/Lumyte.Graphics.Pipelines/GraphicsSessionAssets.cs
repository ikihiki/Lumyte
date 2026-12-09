using System.Runtime.CompilerServices;
using Lumyte.Graphics.Abstractions;

[assembly: InternalsVisibleTo("Lumyte.Graphics.ImageEffects")]

namespace Lumyte.Graphics.Pipelines;

internal sealed class GraphicsSessionAssets(long maximum, Action<long>? reserveParent = null, Action<long>? returnParent = null)
{
    private const long AssetMetadataBytes = 128;
    private readonly Dictionary<SessionSignature, (IDisposable Value, long Bytes, bool Persistent)> _assets = [];
    private readonly List<SessionSignature> _order = [];
    private readonly Dictionary<SessionSignature, (TextureState State, BarrierScope Scope)> _states = [];
    private readonly HashSet<SessionSignature> _used = [];
    private long _bytes;

    internal void Reserve(long bytes)
    {
        if (bytes < 0 || bytes > maximum - _bytes)
        {
            throw new InvalidOperationException("Session resident byte budget exceeded.");
        }

        reserveParent?.Invoke(bytes);
        _bytes += bytes;
    }

    internal void Return(long bytes)
    {
        _bytes -= bytes;
        returnParent?.Invoke(bytes);
    }

    internal T Acquire<T>(SessionSignature key, long bytes, Func<T> create, bool persistent = false)
        where T : IDisposable
    {
        _used.Add(key);
        if (_assets.TryGetValue(key, out (IDisposable Value, long Bytes, bool Persistent) existing))
        {
            return (T)existing.Value;
        }

        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        bytes = checked(bytes + AssetMetadataBytes);
        Reserve(bytes);
        T value;
        try
        {
            value = create();
        }
        catch
        {
            Return(bytes);
            throw;
        }

        _assets.Add(key, (value, bytes, persistent));
        _order.Add(key);
        return value;
    }

    internal bool TryGetState(SessionSignature key, out (TextureState State, BarrierScope Scope) state) => _states.TryGetValue(key, out state);

    internal void PublishState(SessionSignature key, (TextureState State, BarrierScope Scope) state)
    {
        if (!_assets.ContainsKey(key))
        {
            throw new InvalidOperationException("Only resident assets can publish their predicted state.");
        }

        _states[key] = state;
    }

    internal void Begin() => _used.Clear();

    internal void Complete()
    {
        for (int i = _order.Count - 1; i >= 0; i--)
        {
            SessionSignature key = _order[i];
            (IDisposable Value, long Bytes, bool Persistent) asset = _assets[key];
            if (_used.Contains(key) || asset.Persistent)
            {
                continue;
            }

            asset.Value.Dispose();
            Return(asset.Bytes);
            _assets.Remove(key);
            _states.Remove(key);
            _order.RemoveAt(i);
        }
    }

    internal void Release()
    {
        while (_order.Count != 0)
        {
            SessionSignature key = _order[^1];
            (IDisposable value, long bytes, _) = _assets[key];
            value.Dispose();
            Return(bytes);
            _assets.Remove(key);
            _states.Remove(key);
            _order.RemoveAt(_order.Count - 1);
        }

        _used.Clear();
    }
}
