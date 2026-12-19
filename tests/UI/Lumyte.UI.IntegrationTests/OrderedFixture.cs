using Lumyte.Input.Abstractions;
using Lumyte.Platform.Abstractions;
using Lumyte.Tests.Input;
using Lumyte.Windowing.Abstractions;

namespace Lumyte.UI.IntegrationTests;

internal sealed class OrderedFixture(params InputDeviceKind[] kinds) : IWindowInputSource
{
    private readonly FakeInput _input = new(kinds);

    public Guid StreamId => _input.StreamId;

    internal IReadOnlyList<InputDeviceId> Devices => _input.Devices;

    internal Dictionary<WindowId, InputWindowId> Windows { get; } = [];

    internal int Acks => _input.Acks;

    internal bool Aborted => _input.Aborted;

    public void Initialize(IInputDeviceRegistry registry) => _input.Initialize(registry);

    public void Update() => _input.Update();

    public void Shutdown() => _input.Shutdown();

    public void Dispose() => _input.Dispose();

    public InputEventBatch? PeekEvents() => _input.PeekEvents();

    public void CommitEvents(ulong batchId) => _input.CommitEvents(batchId);

    public void AbortEvents() => _input.AbortEvents();

    public bool TryGetInputWindowId(WindowId windowId, out InputWindowId inputWindowId) => Windows.TryGetValue(windowId, out inputWindowId);

    internal void Add(params (int Device, InputWindowId? Window, InputData Data)[] events) => _input.Add(events);
}
