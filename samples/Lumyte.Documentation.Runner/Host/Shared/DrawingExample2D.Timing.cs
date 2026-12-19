namespace Lumyte.Documentation.Examples;

/// <summary>Optional elapsed-time policy for non-physics replay samples.</summary>
public sealed partial class DrawingExample2D
{
    /// <summary>Changes the elapsed-time cap without affecting other examples' default 0.05-second policy.</summary>
    /// <param name="seconds">Positive finite cap, at most one minute.</param>
    /// <returns>This example.</returns>
    public DrawingExample2D WithMaximumTimeStep(float seconds)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!float.IsFinite(seconds) || seconds <= 0 || seconds > 60)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds));
        }

        _maximumTimeStep = seconds;
        return this;
    }
}
