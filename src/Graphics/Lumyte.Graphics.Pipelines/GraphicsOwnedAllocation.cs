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

    internal GraphicsOwnedAllocation(Action<long> reserve, Action<long> release)
    {
        reserve(128);
        _reserve = reserve;
        _release = release;
        _metadataReserved = true;
    }

    internal (TextureState State, BarrierScope Scope)? State { get; set; }

    internal bool Reusing => _value is not null && !_replace;

    internal void Request(ulong count, long elementBytes, Func<IGraphicDevice, ulong, IDisposable> create, bool exact = false)
    {
        _requested = count;
        _elementBytes = elementBytes;
        _create = create;
        _replace = count > _capacity || (exact && count != _capacity);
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
            return _value;
        }

        Release();
        long bytes = checked((long)_requested * _elementBytes);
        _reserve(bytes);
        _reserved = bytes;
        try
        {
            _value = _create!(device, _requested);
            _capacity = _requested;
            _replace = false;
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

    internal void Release()
    {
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
