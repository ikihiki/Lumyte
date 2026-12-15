using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

namespace Lumyte.Input.Advanced.Tests;

/// <summary>Verifies indexed evaluation preserves snapshots, ordering and update semantics.</summary>
public sealed partial class ActionOptimizationTests
{
    private static ActionProfile StickProfile()
        => new([new ActionDefinition("move", ActionValueKind.Axis2D)], [new ActionBinding("move", "move", "game", new InputControl(InputControlKind.ControllerStick, (int)ControllerStick.Left), Vector2.One)], [new InputContext("game")], []);

    private static InputRecord KeyRecord(ulong sequence, int milliseconds, Key key, bool down)
        => Record(sequence, milliseconds, 1, new KeyData(key, down, false));

    private static InputRecord Stick(ulong sequence, int milliseconds, ulong device, Vector2 value)
        => Record(sequence, milliseconds, device, new ControllerStickData(ControllerStick.Left, value));

    private static InputRecord Record(ulong sequence, int milliseconds, ulong device, InputData data)
        => new(new InputDeviceId(device), sequence, At(milliseconds), data);

    private static TimeSpan At(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    private sealed class ObservingProcessor : IActionValueProcessor
    {
        public List<TimeSpan> Times { get; } = new();

        public List<ActionState> States { get; } = new();

        public ActionState Process(ActionState mapped, TimeSpan now)
        {
            Times.Add(now);
            States.Add(mapped);
            return mapped;
        }

        public void Reset()
        {
        }
    }
}
