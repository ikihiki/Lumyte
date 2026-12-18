using System.Numerics;
using Lumyte.Input;
using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;

namespace Lumyte.Documentation.Examples;

// Lesson adapter, not a second recognizer. The browser and deterministic
// scenarios both supply the same samples to the real C# implementation.
internal sealed class InputPad(SignalPreview preview)
{
    private readonly Queue<string> _lines = new();
    private Action<ReadOnlyMemory<InputRecord>, TimeSpan>? _advance;
    private Action<int>? _change;
    private ulong _sequence;

    public string? Controls { get; private set; }

    public InputAxes? Axes { get; private set; }

    public InputToggle? Toggle { get; private set; }

    public InputRange? Range { get; private set; }

    public TimeSpan Now { get; private set; }

    public ActionSystem Connect(string controls, ActionProfile profile, InputBufferOptions? buffer = null)
    {
        var actions = new ActionSystem(profile, buffer);
        preview.Own(actions);
        actions.QueueContextActivation("game");
        actions.Changed += action => Log($"{action.ContextId}/{action.ActionId} · {action.Phase}");
        actions.Recognized += operation => Log($"{operation.RecognitionId} ✓ {operation.At.TotalMilliseconds:F0} ms");
        Listen(controls, actions.Advance);
        Step(0);
        return actions;
    }

    public void Listen(string controls, Action<ReadOnlyMemory<InputRecord>, TimeSpan> advance)
    {
        Controls = controls;
        if (controls.Split(' ').Any(token => token is "Stick" or "Trigger"))
        {
            Axes = new();
        }

        _advance = advance;
        preview.Output(() => _lines.Reverse().ToArray());
    }

    public void Slider(string name, string label, int value, int min, int max, int step, Action<int> change)
    {
        Range = new(name, label, value, min, max, step);
        _change = change;
    }

    public void ToggleButton(string name, string label, bool value, Action<bool> change)
    {
        Toggle = new(name, value);
        preview.Button(label, () =>
        {
            value = !value;
            Toggle = new(name, value);
            change(value);
        });
    }

    public void Step(double milliseconds) => Send("Tick", elapsed: milliseconds);

    public void Tap(string key, double duration = 0)
    {
        Send(key, 1);
        Send(key, 0, elapsed: duration);
    }

    public void Send(string code, double x = 0, double y = 0, double elapsed = 0, int contact = 0, double pressure = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(elapsed);
        Now += TimeSpan.FromMilliseconds(elapsed);
        Action<ReadOnlyMemory<InputRecord>, TimeSpan> advance = _advance ?? throw new InvalidOperationException("No input listener.");
        if (code == "Setting" && Range is { } range)
        {
            int value = Math.Clamp((int)x, range.Min, range.Max);
            value -= (value - range.Min) % range.Step;
            Range = range with { Value = value };
            _change!(value);
            Log($"{range.Label} → {value}");
            advance(ReadOnlyMemory<InputRecord>.Empty, Now);
            return;
        }

        if (code == "Tick")
        {
            advance(ReadOnlyMemory<InputRecord>.Empty, Now);
            return;
        }

        if (code == "Blur")
        {
            if (Axes != null)
            {
                Axes = new();
            }

            Log("フォーカス解除");
            advance(new InputRecord[] { Record(1, new FocusData(false)), Record(2, new FocusData(false)), Record(3, new FocusData(false)) }, Now);
            return;
        }

        if (Axes != null)
        {
            Axes = code switch
            {
                "Stick" => Axes with { X = x, Y = y },
                "Trigger" => Axes with { Trigger = x },
                _ => Axes,
            };
        }

        var position = new Vector2((float)x, (float)y);
        ulong id = (ulong)contact;
        float force = Math.Clamp((float)pressure, 0, 1);
        InputData data = code switch
        {
            "Mouse" => new MouseButtonData(MouseButton.Left, x != 0),
            "Move" => new MouseMoveData(position),
            "Stick" => new ControllerStickData(ControllerStick.Left, position),
            "Trigger" => new ControllerTriggerData(ControllerTrigger.Right, (float)x),
            "South" => new ControllerButtonData(ControllerButton.South, x != 0),
            "Start" => new ControllerButtonData(ControllerButton.Start, x != 0),
            "Touch.Began" => new TouchData(new(id), TouchPhase.Began, position, force),
            "Touch.Moved" => new TouchData(new(id), TouchPhase.Moved, position, force),
            "Touch.Ended" => new TouchData(new(id), TouchPhase.Ended, position, force),
            "Touch.Canceled" => new TouchData(new(id), TouchPhase.Canceled, position, force),
            "Pen.Down" => new PenData(new(id), PenPhase.Down, position, force, true, PenButtons.None, false),
            "Pen.Moved" => new PenData(new(id), PenPhase.Moved, position, force, true, PenButtons.None, false),
            "Pen.Up" => new PenData(new(id), PenPhase.Up, position, force, false, PenButtons.None, false),
            "Pen.Canceled" => new PenData(new(id), PenPhase.Canceled, position, force, false, PenButtons.None, false),
            _ => new KeyData(Enum.Parse<Key>(code), x != 0, false),
        };
        ulong device = data switch
        {
            ControllerButtonData or ControllerStickData or ControllerTriggerData => 2,
            MouseButtonData or MouseMoveData or TouchData or PenData => 3,
            _ => 1,
        };
        Log(data switch
        {
            ControllerStickData or TouchData or PenData or MouseMoveData => $"{code} ({x:0.##}, {y:0.##})",
            ControllerTriggerData => $"{code} {x:F2}",
            _ => $"{code} {(x == 0 ? "↑" : "↓")}",
        });
        advance(new InputRecord[] { Record(device, data) }, Now);
    }

    private InputRecord Record(ulong device, InputData data) => new(new(device), ++_sequence, Now, data);

    private void Log(string line)
    {
        if (_lines.Count == 12)
        {
            _lines.Dequeue();
        }

        _lines.Enqueue($"{Now.TotalSeconds:F2}s  {line}");
    }
}
