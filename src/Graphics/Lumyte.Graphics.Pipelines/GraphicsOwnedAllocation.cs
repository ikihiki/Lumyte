using System.Diagnostics;
using System.Runtime.CompilerServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Owns one physical allocation and its whole-allocation synchronization state, independently of declaration identity.</summary>
internal sealed class GraphicsOwnedAllocation
{
    private readonly Action<long> _reserve;
    private readonly Action<long> _release;
    private IDisposable? _value;
    private Func<IGraphicDevice, ulong, IDisposable>? _create;
    private TextureDesc? _texture;
    private ulong _capacity;
    private ulong _requested;
    private long _elementBytes;
    private long _reserved;
    private bool _replace;
    private bool _metadataReserved;
    private bool _everCreated;

    internal GraphicsOwnedAllocation(Action<long> reserve, Action<long> release)
    {
        reserve(128);
        _reserve = reserve;
        _release = release;
        _metadataReserved = true;
    }

    internal (TextureState State, BarrierScope Scope)? State { get; set; }

    internal long DiagnosticId { get; } = GraphicsAllocationProfiling.Identity();

    internal bool Reusing => _value is not null && !_replace;

    internal void Request(ulong count, long elementBytes, Func<IGraphicDevice, ulong, IDisposable> create)
    {
        _requested = count;
        _elementBytes = elementBytes;
        _create = create;
        _replace = count > _capacity;
    }

    internal void RequestTexture(TextureDesc description)
    {
        // Texture views expose physical dimensions: unlike buffers, image extents cannot be capacity-rounded.
        _replace = _texture is null || _texture.Width != description.Width || _texture.Height != description.Height || _texture.MipLevels != description.MipLevels || _texture.ArrayLayers != description.ArrayLayers || _texture.Format != description.Format || _texture.Usage != description.Usage;
        _texture = description;
        _requested = 1;
        _elementBytes = GraphicsPipelineSession.EstimateBytes(description);
        _create = (device, _) => device.CreateTexture(description);
    }

    internal IDisposable Acquire(IGraphicDevice device)
    {
        if (_value is not null && !_replace)
        {
            if (GraphicsAllocationProfiling.Log.IsEnabled())
            {
                GraphicsAllocationProfiling.Log.Acquire(DiagnosticId, 0, _requested, _capacity, 0);
            }

            return _value;
        }

        bool trace = GraphicsAllocationProfiling.Log.IsEnabled();
        ulong previousCapacity = _capacity;
        int reason = !_everCreated ? 1 : _value is not null ? 2 : 3;
        long started = trace ? Stopwatch.GetTimestamp() : 0;
        Release();
        long bytes = checked((long)_requested * _elementBytes);
        _reserve(bytes);
        _reserved = bytes;
        try
        {
            _value = _create!(device, _requested);
            _capacity = _requested;
            _replace = false;
            _everCreated = true;
            if (trace)
            {
                GraphicsAllocationProfiling.Log.Acquire(DiagnosticId, reason, _requested, previousCapacity, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            }

            return _value;
        }
        catch
        {
            _release(_reserved);
            _reserved = 0;
            throw;
        }
    }

    internal void Publish((TextureState State, BarrierScope Scope) state)
    {
        // Shrinking a buffer touches only the requested prefix. Its unused capacity may retain older
        // accesses; keep a conservative source-scope union for a later request that grows within capacity.
        if (_texture is null && State is { } previous)
        {
            state = (state.State, new(previous.Scope.Stages | state.Scope.Stages, previous.Scope.Access | state.Scope.Access));
        }

        State = state;
    }

    internal void Dispose()
    {
        Release();
        if (_metadataReserved)
        {
            _release(128);
            _metadataReserved = false;
        }
    }

    internal void Release([CallerMemberName] string caller = "")
    {
        if (_value is not null && GraphicsAllocationProfiling.Log.IsEnabled())
        {
            GraphicsAllocationProfiling.Log.Released(DiagnosticId, _capacity, caller);
        }

        _value?.Dispose();
        _value = null;
        if (_reserved != 0)
        {
            _release(_reserved);
            _reserved = 0;
        }

        _capacity = 0;
        State = null;
    }
}
