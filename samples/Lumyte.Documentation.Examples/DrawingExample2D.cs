using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Documentation.Examples;

/// <summary>Owns one example's callbacks; the host supplies input and consumes its actual Canvas2D recording.</summary>
/// <param name="record">Records the current state.</param>
/// <param name="snapshot">Reads scenario-visible state.</param>
/// <param name="pointerMove">Handles logical pointer movement.</param>
/// <param name="click">Handles activation.</param>
/// <param name="dispose">Optional example-owned resource cleanup.</param>
public sealed class DrawingExample2D(Action<Canvas2D> record, Func<DrawingExampleState> snapshot, Action<Vector2>? pointerMove = null, Action? click = null, Action? dispose = null) : IDisposable
{
    private bool _disposed;

    /// <summary>Gets the current scenario-visible state.</summary>
    public DrawingExampleState Snapshot
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return snapshot();
        }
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
