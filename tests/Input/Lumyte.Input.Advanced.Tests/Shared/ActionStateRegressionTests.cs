using System.Numerics;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

namespace Lumyte.Input.Advanced.Tests;

/// <summary>Verifies device selection, release boundaries and scoped interruptions.</summary>
public sealed partial class ActionStateRegressionTests
{
    private static ActionSystem CreateMovement()
    {
        var actions = new ActionSystem(new ActionProfile(
            [new ActionDefinition("move", ActionValueKind.Axis2D), new ActionDefinition("jump", ActionValueKind.Button)],
            [new ActionBinding("move", "move", "game", new InputControl(InputControlKind.ControllerStick, (int)ControllerStick.Left), Vector2.One), new ActionBinding("jump", "jump", "game", InputControl.ForKey(Key.Space), Vector2.UnitX)],
            [new InputContext("game")],
            []));
        actions.QueueContextActivation("game");
        return actions;
    }

    private static ActionSystem CreateTrigger(float releaseThreshold)
    {
        var actions = new ActionSystem(new ActionProfile(
            [new ActionDefinition("fire", ActionValueKind.Button)],
            [new ActionBinding("trigger", "fire", "game", new InputControl(InputControlKind.ControllerTrigger, (int)ControllerTrigger.Right), Vector2.UnitX, ReleaseThreshold: releaseThreshold)],
            [new InputContext("game")],
            []));
        actions.QueueContextActivation("game");
        return actions;
    }

    private static InputRecord Stick(ulong sequence, int milliseconds, Vector2 value)
        => new(new InputDeviceId(1), sequence, At(milliseconds), new ControllerStickData(ControllerStick.Left, value));

    private static InputRecord Trigger(ulong sequence, int milliseconds, float value)
        => new(new InputDeviceId(1), sequence, At(milliseconds), new ControllerTriggerData(ControllerTrigger.Right, value));

    private static InputRecord KeyRecord(ulong sequence, int milliseconds, Key key, bool down, ulong device = 1)
        => new(new InputDeviceId(device), sequence, At(milliseconds), new KeyData(key, down, false));

    private static InputRecord Disconnect(ulong sequence, int milliseconds, ulong device)
        => new(new InputDeviceId(device), sequence, At(milliseconds), new DeviceDisconnectedData());

    private static TimeSpan At(int milliseconds) => TimeSpan.FromMilliseconds(milliseconds);

    private sealed class CountingProcessor : IActionValueProcessor
    {
        public int ResetCount { get; private set; }

        public ActionState Process(ActionState mapped, TimeSpan now) => mapped;

        public void Reset() => ResetCount++;
    }

    private sealed class DelayedRecognizer : IActionRecognizer
    {
        private ActionEvent? _started;

        public IReadOnlyList<RecognizedAction> Advance(IReadOnlyList<ActionEvent> events, TimeSpan now)
        {
            foreach (ActionEvent action in events)
            {
                if (action.Phase == ActionPhase.Started)
                {
                    _started = action;
                }
                else if (action.Phase == ActionPhase.Canceled)
                {
                    _started = null;
                }
            }

            if (_started is not null && now - _started.At >= At(50))
            {
                var result = new RecognizedAction("custom-hold", _started.ContextId, _started.At + At(50), _started.Value, _started.Devices);
                _started = null;
                return new[] { result };
            }

            return [];
        }

        public void Reset() => _started = null;
    }
}
