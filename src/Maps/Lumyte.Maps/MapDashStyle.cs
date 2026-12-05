namespace Lumyte.Maps;

/// <summary>A bounded immutable alternating on/off pattern measured in logical pixels.</summary>
public sealed class MapDashStyle
{
    /// <summary>Initializes a new instance of the <see cref="MapDashStyle"/> class.</summary>
    /// <param name="pattern">An even number of positive finite on/off lengths, at most 32.</param>
    /// <param name="offset">Finite logical-pixel phase; wraps around the cycle.</param>
    public MapDashStyle(IReadOnlyList<float> pattern, float offset = 0)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        if (pattern.Count < 2 || pattern.Count > 32 || pattern.Count % 2 != 0 || !float.IsFinite(offset))
        {
            throw new ArgumentOutOfRangeException(nameof(pattern));
        }

        float[] snapshot = pattern.ToArray();
        if (snapshot.Any(length => !float.IsFinite(length) || length <= 0))
        {
            throw new ArgumentOutOfRangeException(nameof(pattern));
        }

        Pattern = Array.AsReadOnly(snapshot);
        Cycle = snapshot.Sum(length => (double)length);
        Minimum = snapshot.Min();
        Offset = offset;
    }

    /// <summary>Gets the immutable on/off lengths.</summary>
    public IReadOnlyList<float> Pattern { get; }

    /// <summary>Gets the logical-pixel phase.</summary>
    public float Offset { get; }

    internal double Cycle { get; }

    internal double Minimum { get; }
}
