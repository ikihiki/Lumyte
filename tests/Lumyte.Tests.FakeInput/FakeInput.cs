using Lumyte.Input.Abstractions;

namespace Lumyte.Tests.Input;

/// <summary>Records deterministic normalized input without platform windows, event pumps or native devices.</summary>
/// <param name="kinds">Logical recording device kinds; copied before registration.</param>
/// <remarks>Use from one serialized owner. Registration transfers device ownership to the registry, not the source.</remarks>
public sealed class FakeInput(params InputDeviceKind[] kinds) : IOrderedInputSource
{
    private readonly InputDeviceKind[] _kinds = kinds?.ToArray() ?? throw new ArgumentNullException(nameof(kinds));
    private readonly List<Device> _devices = [];
    private readonly List<InputDeviceId> _ids = [];
    private readonly Queue<InputEventBatch> _events = [];
    private ulong _id;
    private ulong _cause;
    private ulong _committed;
    private bool _initialized;
    private bool _stopped;
    private bool _disposed;

    /// <inheritdoc/>
    public Guid StreamId { get; } = Guid.NewGuid();

    /// <summary>Gets registered device identities in descriptor order, independently of event acquisition order.</summary>
    public IReadOnlyList<InputDeviceId> Devices => _ids.AsReadOnly();

    /// <summary>Gets the number of acknowledged batches, excluding repeated acknowledgments.</summary>
    public int Acks { get; private set; }

    /// <summary>Gets a value indicating whether acquisition was explicitly aborted.</summary>
    public bool Aborted { get; private set; }

    /// <summary>Gets device disposals for checking the source/registry ownership boundary.</summary>
    public int DeviceDisposals => _devices.Sum(device => device.Disposals);

    /// <inheritdoc/>
    public void Initialize(IInputDeviceRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_initialized || _stopped)
        {
            throw new InvalidOperationException("A fake input source can only initialize once.");
        }

        _initialized = true;
        foreach (InputDeviceKind kind in _kinds)
        {
            var device = new Device(kind);
            _devices.Add(device);
            InputDeviceId id;
            try
            {
                id = registry.RegisterDevice(device);
            }
            catch
            {
                // Only a rejected registration remains owned by the source.
                device.Dispose();
                _stopped = true;
                throw;
            }

            _ids.Add(id);
        }
    }

    /// <inheritdoc/>
    public void Update() => ObjectDisposedException.ThrowIf(_disposed, this);

    /// <inheritdoc/>
    public void Shutdown() => _stopped = true;

    /// <inheritdoc/>
    public InputEventBatch? PeekEvents()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return _events.TryPeek(out InputEventBatch? batch) ? batch : null;
    }

    /// <inheritdoc/>
    public void CommitEvents(ulong batchId)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (batchId != 0 && batchId == _committed)
        {
            return;
        }

        if (!_events.TryPeek(out InputEventBatch? batch) || batch.Id != batchId)
        {
            throw new ArgumentException("Only the first unacknowledged batch can be committed.", nameof(batchId));
        }

        _events.Dequeue();
        _committed = batchId;
        Acks++;
    }

    /// <inheritdoc/>
    public void AbortEvents()
    {
        Aborted = true;
        _stopped = true;
        _events.Clear();
    }

    /// <summary>Copies an acquisition batch, including explicit empty boundaries used to advance processor time.</summary>
    /// <param name="events">Device indices, optional input-window identities, and normalized input in acquisition order.</param>
    public void Add(params (int Device, InputWindowId? Window, InputData Data)[] events)
    {
        ArgumentNullException.ThrowIfNull(events);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!_initialized || _stopped)
        {
            throw new InvalidOperationException("Initialize the source before acquisition, and do not acquire after shutdown or abort.");
        }

        ulong cause = _cause;
        var acquired = new InputSourceEvent[events.Length];
        for (int index = 0; index < events.Length; index++)
        {
            (int device, InputWindowId? window, InputData data) = events[index];
            ArgumentOutOfRangeException.ThrowIfNegative(device);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(device, _ids.Count);
            ArgumentNullException.ThrowIfNull(data);
            acquired[index] = new(_ids[device], window, checked(++cause), data);
        }

        var batch = new InputEventBatch(checked(_id + 1), cause, acquired);
        _events.Enqueue(batch);
        _id = batch.Id;
        _cause = cause;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _stopped = true;
        _disposed = true;
        _events.Clear();

        // Successfully registered devices belong to the registry through final drain.
    }

    private sealed class Device(InputDeviceKind kind) : IInputDevice
    {
        public InputDeviceDescriptor Descriptor { get; } = new(kind, "fake-input", InputDeviceIdentityKind.Logical);

        internal int Disposals { get; private set; }

        public IReadOnlyList<InputData> DrainEvents() => throw new InvalidOperationException("Use ordered batches, not per-device polling.");

        public void Dispose() => Disposals++;
    }
}
