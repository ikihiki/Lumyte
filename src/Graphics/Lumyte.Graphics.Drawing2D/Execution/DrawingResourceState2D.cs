using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal sealed class DrawingResourceState2D : IDisposable
{
    private readonly object _gate = new();
    private readonly List<IDisposable> _failedCleanup = [];
    private readonly IGraphicDevice? _device;
    private readonly Action? _validate;
    private readonly long _numericPoolBudget;
    private DrawingResources2D? _resources;
    private IDisposable? _owner;
    private SolidRectangleResources2D? _rectangles;
    private DrawRecordResources2D? _records;
    private int _users = 1;
    private bool _returned;
    private bool _closing;
    private bool _retryingCleanup;

    internal DrawingResourceState2D(IGraphicDevice? device, DrawingResources2D? resources = null, IDisposable? owner = null, Action? validate = null, long numericPoolBudget = 8 * 1024 * 1024)
    {
        if (resources is not null && !ReferenceEquals(device, resources.Device))
        {
            throw new ArgumentException("Drawing resources belong to a different physical device.", nameof(resources));
        }

        if (resources is null && (owner is not null || validate is not null))
        {
            throw new ArgumentException("An external owner or validator requires explicit drawing resources.", nameof(resources));
        }

        (_device, _resources, _owner, _validate) = (device, resources, owner, validate);
        _numericPoolBudget = numericPoolBudget;
    }

    internal PathGeometryCache2D GeometryCache { get; } = new();

    internal DrawingResources2D Resources
    {
        get
        {
            lock (_gate)
            {
                EnsureResources();
                Validate();
                return _resources!;
            }
        }
    }

    internal long IdleRecordBytes
    {
        get
        {
            lock (_gate)
            {
                return _records?.NumericPool.IdleBytes ?? 0;
            }
        }
    }

    internal long NumericReuseHits => _records?.NumericPool.Hits ?? 0;

    internal long ReusedNumericUploadBytes => _records?.NumericPool.ReusedUploadBytes ?? 0;

    public void Dispose()
    {
        lock (_gate)
        {
            if (_returned)
            {
                return;
            }

            RetryCleanup();
            Release();
            _returned = true;
        }
    }

    internal void AccountCpuMemory(Dictionary<object, long> owners)
    {
        lock (_gate)
        {
            owners.TryAdd(GeometryCache, GeometryCache.Bytes);
            _records?.NumericPool.AccountIdleCpuMemory(owners);
        }
    }

    internal void ValidateDevice(IGraphicDevice device)
    {
        if (!ReferenceEquals(_device, device))
        {
            throw new ArgumentException("Drawing resources belong to a different physical device.", nameof(device));
        }
    }

    internal IDisposable Retain()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_returned || _closing, this);
            EnsureResources();
            Validate();
            var use = new Use(this);
            _users++;
            return use;
        }
    }

    internal SolidRectangleResources2D? Rectangles()
    {
        lock (_gate)
        {
            EnsureResources();
            Validate();
            GraphicsPipelineDesc pipeline = _resources!.Pipeline.Desc;
            if (!ReferenceEquals(pipeline.VertexShader.Artifact, DrawingShaders2D.Vertex)
                || !ReferenceEquals(pipeline.FragmentShader?.Artifact, DrawingShaders2D.Fragment)
                || pipeline.TopologyClass != PrimitiveTopologyClass.Triangle || pipeline.AlphaToCoverageEnable)
            {
                return null;
            }

            return _rectangles ??= new(_resources.Device);
        }
    }

    internal DrawRecordResources2D? Records()
    {
        lock (_gate)
        {
            EnsureResources();
            Validate();
            GraphicsPipelineDesc pipeline = _resources!.Pipeline.Desc;
            if (!ReferenceEquals(pipeline.VertexShader.Artifact, DrawingShaders2D.Vertex)
                || !ReferenceEquals(pipeline.FragmentShader?.Artifact, DrawingShaders2D.Fragment)
                || pipeline.TopologyClass != PrimitiveTopologyClass.Triangle || pipeline.AlphaToCoverageEnable)
            {
                return null;
            }

            return _records ??= new(_resources.Device, _numericPoolBudget);
        }
    }

    internal void TrimIdleRecordStorage(long maximum)
    {
        lock (_gate)
        {
            _records?.NumericPool.Trim(maximum);
        }
    }

    internal void Validate()
    {
        lock (_gate)
        {
            RetryCleanup();
            ObjectDisposedException.ThrowIf(_users == 0 || _closing, this);
            _validate?.Invoke();
        }
    }

    internal IDisposable CleanupOwner(IDisposable resource) => new CleanupUse(this, resource);

    internal void CleanupAfterFailure(IDisposable resource, Exception preparationFailure)
    {
        try
        {
            resource.Dispose();
        }
        catch (Exception cleanupFailure)
        {
            lock (_gate)
            {
                _failedCleanup.Add(resource);
            }

            throw new AggregateException("Preparation and cleanup failed; the renderer resource owner retains pending retries.", preparationFailure, cleanupFailure);
        }
    }

    private void RetryCleanup()
    {
        if (_retryingCleanup)
        {
            return;
        }

        _retryingCleanup = true;
        try
        {
            while (_failedCleanup.Count != 0)
            {
                _failedCleanup[^1].Dispose();
                _failedCleanup.RemoveAt(_failedCleanup.Count - 1);
            }
        }
        finally
        {
            _retryingCleanup = false;
        }
    }

    private void EnsureResources()
    {
        if (_resources is not null)
        {
            return;
        }

        ObjectDisposedException.ThrowIf(_returned || _closing, this);
        IGraphicDevice device = _device ?? throw new InvalidOperationException("Drawing requires a physical device.");

        // A failed earlier cleanup must finish before a new set of default resources is constructed.
        _owner?.Dispose();
        var native = new NativeOwner();
        _owner = native;
        try
        {
            IGraphicsShader vertex = native.Add(device.CreateShader(DrawingShaders2D.Vertex));
            IGraphicsShader fragment = native.Add(device.CreateShader(DrawingShaders2D.Fragment));
            IGraphicsPipeline pipeline = native.Add(device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment }));
            _resources = new(device, pipeline);
        }
        catch (Exception error)
        {
            try
            {
                native.Dispose();
                _owner = null;
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(error, cleanup);
            }

            throw;
        }
    }

    private void Release()
    {
        if (_users == 1)
        {
            _closing = true;
            GeometryCache.Clear();
            _records?.Dispose();
            _records = null;
            _rectangles?.Dispose();
            _rectangles = null;
            _owner?.Dispose();
            _owner = null;
        }

        _users--;
    }

    private sealed class CleanupUse(DrawingResourceState2D state, IDisposable resource) : IDisposable
    {
        private bool _returned;

        public void Dispose()
        {
            if (_returned)
            {
                return;
            }

            try
            {
                resource.Dispose();
                _returned = true;
            }
            catch
            {
                lock (state._gate)
                {
                    state._failedCleanup.Add(resource);
                    _returned = true;
                }

                throw;
            }
        }
    }

    private sealed class Use(DrawingResourceState2D state) : IDisposable
    {
        private bool _returned;

        public void Dispose()
        {
            lock (state._gate)
            {
                if (_returned)
                {
                    return;
                }

                state.Release();
                _returned = true;
            }
        }
    }

    private sealed class NativeOwner : IDisposable
    {
        private readonly List<IDisposable> _resources = [];

        public void Dispose()
        {
            while (_resources.Count != 0)
            {
                _resources[^1].Dispose();
                _resources.RemoveAt(_resources.Count - 1);
            }
        }

        internal T Add<T>(T resource)
            where T : IDisposable
        {
            _resources.Add(resource);
            return resource;
        }
    }
}
