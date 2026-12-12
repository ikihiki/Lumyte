using System.Runtime.CompilerServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Pipelines;

/// <summary>Direct, typed allocation arenas owned by one renderer, with separate positional invocation owners.</summary>
internal sealed class GraphicsRendererStorage(Action<long> reserve, Action<long> release)
{
    private readonly long _diagnosticId = GraphicsAllocationProfiling.Identity();
    private readonly IDisposable _ownerBudget = ReserveMetadata(reserve, release);
    private readonly List<GraphicsRendererStorage> _invocations = [];
    private readonly List<BufferLane> _buffers = [];
    private readonly List<GraphicsOwnedAllocation> _textures = [];
    private readonly List<(SamplerDesc Description, IGraphicsSampler? Sampler, IDisposable Budget)> _samplers = [];
    private ArgumentTableOwnedPages? _argumentPages;
    private int _sampler;
    private long _laneMetadata;
    private int _invocation;
    private int _texture;

    internal bool RetainedMode { get; set; }

    internal bool PreserveContent { get; set; }

    internal IDisposable? RetainedState { get; set; }

    internal Func<IGraphicsTexture, TextureViewDesc, IGraphicsTextureView>? RetainedView { get; set; }

    internal ArgumentTableOwnedPages ArgumentPages => _argumentPages ??= new(reserve, release);

    internal GraphicsRendererStorage CreateIndependent(Func<bool>? evict = null, [CallerMemberName] string caller = "", [CallerFilePath] string file = "")
    {
        void ReserveWithEviction(long bytes)
        {
            while (true)
            {
                try
                {
                    reserve(bytes);
                    return;
                }
                catch (InvalidOperationException failure) when (GraphicsResidentBudget.IsExceeded(failure) && evict is not null && evict())
                {
                    // Only completed, non-visible owners may be selected by the caller.
                }
            }
        }

        var created = new GraphicsRendererStorage(ReserveWithEviction, release);
        if (GraphicsAllocationProfiling.Log.IsEnabled())
        {
            GraphicsAllocationProfiling.Log.Owner(created._diagnosticId, _diagnosticId, $"{Path.GetFileName(file)}:{caller}");
        }

        return created;
    }

    internal void VisitRetained(Action<IDisposable> visit)
    {
        if (RetainedState is { } state)
        {
            visit(state);
        }

        foreach (GraphicsRendererStorage owner in _invocations)
        {
            owner.VisitRetained(visit);
        }
    }

    internal IGraphicsSampler RetainedSampler(IGraphicDevice device, SamplerDesc description)
    {
        int index = _sampler++;
        if (index < _samplers.Count && _samplers[index].Description == description && _samplers[index].Sampler is not null)
        {
            return _samplers[index].Sampler!;
        }

        if (index < _samplers.Count)
        {
            _samplers[index].Sampler?.Dispose();
            _samplers[index].Budget.Dispose();
            _samplers[index] = (description, null, _samplers[index].Budget);
        }

        IDisposable budget = ReserveRecording();
        try
        {
            IGraphicsSampler sampler = device.CreateSampler(description);
            if (index < _samplers.Count)
            {
                _samplers[index] = (description, sampler, budget);
            }
            else
            {
                _samplers.Add((description, sampler, budget));
            }

            return sampler;
        }
        catch
        {
            budget.Dispose();
            throw;
        }
    }

    internal void Reserve(long bytes) => reserve(bytes);

    internal void Return(long bytes) => release(bytes);

    internal IDisposable ReserveRecording(long bytes = 128)
    {
        reserve(bytes);
        return new MetadataBudget(release, bytes);
    }

    internal void Begin()
    {
        _sampler = 0;
        _invocation = 0;
        _texture = 0;
        foreach (BufferLane lane in _buffers)
        {
            lane.Cursor = 0;
        }
    }

    internal GraphicsRendererStorage NextInvocation()
    {
        if (_invocation == _invocations.Count)
        {
            var created = new GraphicsRendererStorage(reserve, release);
            if (GraphicsAllocationProfiling.Log.IsEnabled())
            {
                GraphicsAllocationProfiling.Log.Owner(created._diagnosticId, _diagnosticId, nameof(NextInvocation));
            }

            try
            {
                _invocations.Add(created);
            }
            catch
            {
                created.Release();
                throw;
            }
        }

        GraphicsRendererStorage owner = _invocations[_invocation++];
        owner.Begin();
        return owner;
    }

    internal GraphicsOwnedAllocation Buffer<T>(BufferDesc<T> description)
        where T : unmanaged
    {
        BufferLane? lane = _buffers.FirstOrDefault(lane => lane.Type == typeof(IGraphicsBuffer<T>) && lane.Memory == description.Memory && lane.Usage == description.Usage);
        if (lane is null)
        {
            lane = AddLane(typeof(IGraphicsBuffer<T>), description.Memory, description.Usage, null);
        }

        GraphicsOwnedAllocation slot = Next(lane);
        if (GraphicsAllocationProfiling.Log.IsEnabled())
        {
            GraphicsAllocationProfiling.Log.Request(slot.DiagnosticId, _diagnosticId, typeof(T).FullName ?? typeof(T).Name, (int)description.Memory, description.Count, System.Runtime.CompilerServices.Unsafe.SizeOf<T>());
        }

        slot.Request(description.Count, checked((long)System.Runtime.CompilerServices.Unsafe.SizeOf<T>()), (device, count) => device.CreateBuffer(description with { Count = count }));
        return slot;
    }

    internal GraphicsOwnedAllocation ShaderData<T>(ShaderArtifact artifact, ulong count, MemoryPreference memory)
        where T : struct, IShaderArguments
    {
        // Artifact identity selects the allocator's concrete transfer ABI, not a graph compatibility key.
        BufferLane? lane = _buffers.FirstOrDefault(lane => lane.Type == typeof(IGraphicsShaderDataBuffer<T>) && lane.Memory == memory && ReferenceEquals(lane.Artifact, artifact));
        if (lane is null)
        {
            lane = AddLane(typeof(IGraphicsShaderDataBuffer<T>), memory, default, artifact);
        }

        GraphicsOwnedAllocation slot = Next(lane);

        // The allocation retains capacity; shader references and transfers expose only the declared active range.
        // Unread tail bytes, including old opaque references, do not require a smaller allocation.
        if (GraphicsAllocationProfiling.Log.IsEnabled())
        {
            GraphicsAllocationProfiling.Log.Request(slot.DiagnosticId, _diagnosticId, typeof(T).FullName ?? typeof(T).Name, (int)memory, count, T.TransferSize);
        }

        slot.Request(count, T.TransferSize, (device, capacity) => device.CreateShaderDataBuffer<T>(artifact, capacity, memory));
        return slot;
    }

    internal GraphicsOwnedAllocation Texture(TextureDesc description)
    {
        if (_texture == _textures.Count)
        {
            AddSlot(_textures);
        }

        GraphicsOwnedAllocation slot = _textures[_texture++];
        slot.RequestTexture(description);
        return slot;
    }

    internal void Release(bool close = true)
    {
        if (GraphicsAllocationProfiling.Log.IsEnabled())
        {
            GraphicsAllocationProfiling.Log.OwnerReleased(_diagnosticId, close, GraphicsAllocationProfiling.Caller());
        }

        RetainedState?.Dispose();
        RetainedState = null;
        _argumentPages?.Dispose();
        _argumentPages = null;
        while (_samplers.Count != 0)
        {
            _samplers[^1].Sampler?.Dispose();
            _samplers[^1].Budget.Dispose();
            _samplers.RemoveAt(_samplers.Count - 1);
        }

        _samplers.TrimExcess();

        // First release native storage, retaining metadata reservations if any native cleanup fails.
        foreach (GraphicsRendererStorage owner in _invocations)
        {
            owner.Release(close: false);
        }

        foreach (BufferLane lane in _buffers)
        {
            foreach (GraphicsOwnedAllocation slot in lane.Slots)
            {
                slot.Release();
            }
        }

        foreach (GraphicsOwnedAllocation slot in _textures)
        {
            slot.Release();
        }

        // Native release succeeded everywhere. Drop retained backing arrays as metadata is returned.
        foreach (GraphicsRendererStorage owner in _invocations)
        {
            owner.Release();
        }

        _invocations.Clear();
        _invocations.TrimExcess();
        foreach (BufferLane lane in _buffers)
        {
            foreach (GraphicsOwnedAllocation slot in lane.Slots)
            {
                slot.Dispose();
            }

            lane.Slots.Clear();
            lane.Slots.TrimExcess();
        }

        foreach (GraphicsOwnedAllocation slot in _textures)
        {
            slot.Dispose();
        }

        _buffers.Clear();
        _buffers.TrimExcess();
        _textures.Clear();
        _textures.TrimExcess();
        release(_laneMetadata);
        _laneMetadata = 0;
        Begin();
        if (close)
        {
            _ownerBudget.Dispose();
        }
    }

    private static IDisposable ReserveMetadata(Action<long> reserve, Action<long> release)
    {
        reserve(128);
        return new MetadataBudget(release, 128);
    }

    private GraphicsOwnedAllocation Next(BufferLane lane)
    {
        if (lane.Cursor == lane.Slots.Count)
        {
            AddSlot(lane.Slots);
        }

        return lane.Slots[lane.Cursor++];
    }

    private BufferLane AddLane(Type type, MemoryPreference memory, BufferUsage usage, ShaderArtifact? artifact)
    {
        reserve(128);
        try
        {
            var lane = new BufferLane(type, memory, usage, artifact);
            _buffers.Add(lane);
            _laneMetadata += 128;
            return lane;
        }
        catch
        {
            release(128);
            throw;
        }
    }

    private void AddSlot(List<GraphicsOwnedAllocation> slots)
    {
        var slot = new GraphicsOwnedAllocation(reserve, release);
        try
        {
            slots.Add(slot);
        }
        catch
        {
            slot.Dispose();
            throw;
        }
    }

    private sealed class MetadataBudget(Action<long> release, long bytes) : IDisposable
    {
        private bool _released;

        public void Dispose()
        {
            if (!_released)
            {
                release(bytes);
                _released = true;
            }
        }
    }

    private sealed class BufferLane(Type type, MemoryPreference memory, BufferUsage usage, ShaderArtifact? artifact)
    {
        internal Type Type { get; } = type;

        internal MemoryPreference Memory { get; } = memory;

        internal BufferUsage Usage { get; } = usage;

        internal ShaderArtifact? Artifact { get; } = artifact;

        internal List<GraphicsOwnedAllocation> Slots { get; } = [];

        internal int Cursor { get; set; }
    }
}
