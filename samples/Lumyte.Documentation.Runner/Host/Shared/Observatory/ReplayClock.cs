namespace Lumyte.Documentation.Examples.Observatory;

/// <summary>Explicit finite demo clock. Seeking pauses; reaching the end never wraps silently.</summary>
public sealed class ReplayClock
{
    /// <summary>Gets the scenario position in seconds.</summary>
    public double Position { get; private set; } = 480;

    /// <summary>Gets a value indicating whether time advances.</summary>
    public bool Playing { get; private set; }

    /// <summary>Gets the playback multiplier.</summary>
    public double Speed { get; private set; } = 1;

    /// <summary>Starts or pauses; an explicit play at the end restarts from zero.</summary>
    public void Toggle()
    {
        if (!Playing && Position >= ShopScenario.Duration)
        {
            Position = 0;
        }

        Playing = !Playing;
    }

    /// <summary>Pauses at a clamped finite position.</summary>
    /// <param name="second">Desired scenario second.</param>
    public void Seek(double second)
    {
        if (!double.IsFinite(second))
        {
            throw new ArgumentOutOfRangeException(nameof(second));
        }

        Position = Math.Clamp(second, 0, ShopScenario.Duration);
        Playing = false;
    }

    /// <summary>Changes speed without moving time.</summary>
    /// <param name="speed">Positive multiplier no greater than 16.</param>
    public void SetSpeed(double speed)
    {
        if (!double.IsFinite(speed) || speed <= 0 || speed > 16)
        {
            throw new ArgumentOutOfRangeException(nameof(speed));
        }

        Speed = speed;
    }

    /// <summary>Consumes explicit elapsed time; wall-clock time is never consulted.</summary>
    /// <param name="seconds">Finite nonnegative elapsed time.</param>
    public void Advance(double seconds)
    {
        if (!double.IsFinite(seconds) || seconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds));
        }

        if (Playing)
        {
            Position = Math.Min(ShopScenario.Duration, Position + (seconds * Speed));
            Playing = Position < ShopScenario.Duration;
        }
    }
}
