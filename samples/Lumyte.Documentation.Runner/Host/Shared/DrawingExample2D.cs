using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.UI;

namespace Lumyte.Documentation.Examples;

/// <summary>Owns one example's callbacks; the host supplies input and consumes its actual Canvas2D recording.</summary>
/// <param name="record">Records the current state.</param>
/// <param name="snapshot">Reads scenario-visible state.</param>
/// <param name="pointerMove">Handles logical pointer movement.</param>
/// <param name="click">Handles activation.</param>
/// <param name="dispose">Optional example-owned resource cleanup.</param>
/// <param name="advance">Optional time step with a keyboard direction and elapsed seconds.</param>
/// <param name="playing">Requests another frame without keyboard input.</param>
/// <param name="caption">Readable game or experiment state.</param>
/// <param name="input">Optional raw UI input delivery.</param>
/// <param name="tap">Optional point-specific activation, distinct from a keyboard click.</param>
public sealed class DrawingExample2D(
    Action<Canvas2D> record,
    Func<DrawingExampleState> snapshot,
    Action<Vector2>? pointerMove = null,
    Action? click = null,
    Action? dispose = null,
    Action<Vector2, float>? advance = null,
    Func<bool>? playing = null,
    Func<string>? caption = null,
    Action<Vector2>? tap = null,
    Action<UiInput>? input = null) : IDisposable
{
    private bool _disposed;

    /// <summary>Gets a value indicating whether this example accepts raw UI input.</summary>
    public bool AcceptsInput => input is not null;

    /// <summary>Gets a value indicating whether this example accepts timed input.</summary>
    public bool IsTimed => advance is not null;

    /// <summary>Gets a value indicating whether to keep advancing in the absence of input.</summary>
    public bool IsPlaying => !_disposed && (playing?.Invoke() ?? false);

    /// <summary>Gets the optional human-readable state.</summary>
    public string? Caption => _disposed ? null : caption?.Invoke();

    /// <summary>Gets the current scenario-visible state.</summary>
    public DrawingExampleState Snapshot
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return snapshot();
        }
    }

    /// <summary>Delivers host input without synthesizing clicks.</summary>
    /// <param name="value">The host input.</param>
    public void Dispatch(UiInput value)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(value);
        input?.Invoke(value);
    }

    /// <summary>Advances a timed example with a bounded step, including after an inactive tab resumes.</summary>
    /// <param name="direction">Keyboard axes, or zero for pointer-driven motion.</param>
    /// <param name="seconds">Elapsed time since the preceding update.</param>
    public void Advance(Vector2 direction, float seconds)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!float.IsFinite(seconds) || seconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds));
        }

        advance?.Invoke(direction, Math.Min(seconds, 0.05f));
    }

    /// <summary>Dispatches logical input through the same entry point for a browser and scenario.</summary>
    /// <param name="position">Logical pointer position.</param>
    public void MovePointer(Vector2 position)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        pointerMove?.Invoke(position);
    }

    /// <summary>Dispatches activation through the shared input entry point.</summary>
    public void Click()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        click?.Invoke();
    }

    /// <summary>Activates a point, falling back to ordinary click behavior.</summary>
    /// <param name="position">Logical pointer position.</param>
    public void Tap(Vector2 position)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (tap is not null)
        {
            tap(position);
        }
        else
        {
            Click();
        }
    }

    /// <summary>Records real Drawing2D commands for the current state.</summary>
    /// <returns>An immutable recording.</returns>
    public DrawList2D Record()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var canvas = new Canvas2D();
        canvas.Begin();
        record(canvas);
        return canvas.End();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            dispose?.Invoke();
        }
    }
}
