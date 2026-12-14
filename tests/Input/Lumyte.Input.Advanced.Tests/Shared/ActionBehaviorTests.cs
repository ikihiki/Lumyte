using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

namespace Lumyte.Input.Advanced.Tests;

/// <summary>Verifies combined operations, corrections and arbitration.</summary>
public sealed partial class ActionBehaviorTests
{
    private static InputRecord Trigger(ulong sequence, float value, ulong device)
        => new(new InputDeviceId(device), sequence, At((int)sequence), new ControllerTriggerData(ControllerTrigger.Right, value));

    private static ActionSystem Create(RecognitionKind recognition)
    {
        var actions = new ActionSystem(new ActionProfile(
            [new ActionDefinition("a", ActionValueKind.Button), new ActionDefinition("b", ActionValueKind.Button)],
            [new ActionBinding("a", "a", "game", InputControl.ForKey(Key.A), Vector2.UnitX), new ActionBinding("b", "b", "game", InputControl.ForKey(Key.B), Vector2.UnitX)],
            [new InputContext("game")],
            [new RecognitionDefinition("combo", "game", recognition, ["a", "b"], At(100))]));
        actions.QueueContextActivation("game");
        return actions;
    }

    private static InputRecord KeyRecord(ulong sequence, int milliseconds, Key key, bool down, ulong device = 1)
        => new(new InputDeviceId(device), sequence, At(milliseconds), new KeyData(key, down, false));

    private static TimeSpan At(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    private sealed class HalfValueProcessor : IActionValueProcessor
    {
        public ActionState Process(ActionState mapped, TimeSpan now) => mapped with { Value = mapped.Value * 0.5f };

        public void Reset()
        {
        }
    }

    private sealed class TimerRecognizer : IActionRecognizer
    {
        public int CallCount { get; private set; }

        public IReadOnlyList<RecognizedAction> Advance(IReadOnlyList<ActionEvent> events, TimeSpan now)
        {
            CallCount++;
            return CallCount == 2 ? new[] { new RecognizedAction("custom", "game", now, Vector2.UnitX, []) } : [];
        }

        public void Reset()
        {
        }
    }
}
