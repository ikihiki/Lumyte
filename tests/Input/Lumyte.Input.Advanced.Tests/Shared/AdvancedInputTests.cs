using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

namespace Lumyte.Input.Advanced.Tests;

/// <summary>Verifies correction, mapping and operation lifecycle behavior.</summary>
public sealed partial class AdvancedInputTests
{
    private static ActionSystem Create()
    {
        var actions = new ActionSystem(Profile());
        actions.QueueContextActivation("game");
        return actions;
    }

    private static ActionProfile Profile() => new([new ActionDefinition("jump", ActionValueKind.Button)], [new ActionBinding("jump-key", "jump", "game", InputControl.ForKey(Key.Space), Vector2.UnitX)], [new InputContext("game")], [new RecognitionDefinition("press", "game", RecognitionKind.Press, ["jump"], At(100))]);

    private static InputRecord Record(ulong sequence, int milliseconds, bool down, Key key = Key.Space) => new(new InputDeviceId(1), sequence, At(milliseconds), new KeyData(key, down, false));

    private static TimeSpan At(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    private sealed class TestDevice(InputDeviceKind kind) : IInputDevice
    {
        private readonly List<InputData> _queue = new();

        public InputDeviceDescriptor Descriptor { get; } = new(kind, "test", InputDeviceIdentityKind.Physical);

        public int DisposeCount { get; private set; }

        public int DrainCount { get; private set; }

        public void Enqueue(InputData data) => _queue.Add(data);

        public IReadOnlyList<InputData> DrainEvents()
        {
            DrainCount++;
            InputData[] result = _queue.ToArray();
            _queue.Clear();
            return result;
        }

        public void Dispose() => DisposeCount++;
    }

    private sealed class TestSource(TestDevice device) : IInputSource
    {
        public InputDeviceId Id { get; private set; }

        public int DisposeCount { get; private set; }

        public void Initialize(IInputDeviceRegistry registry)
        {
            Id = registry.RegisterDevice(device);
            device.Enqueue(new FocusData(true));
        }

        public void Update()
        {
        }

        public void Shutdown()
        {
        }

        public void Dispose() => DisposeCount++;
    }

    private sealed class RejectingRegistry : IInputDeviceRegistry
    {
        public InputDeviceId RegisterDevice(IInputDevice device) => throw new InvalidOperationException();

        public void UnregisterDevice(InputDeviceId device)
        {
        }
    }
}
