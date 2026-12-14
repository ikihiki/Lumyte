namespace Lumyte.Virtualization;

/// <summary>Allocation-free selection of fixed-extent rows or columns.</summary>
public static class VirtualIndexRange
{
    /// <summary>Selects a clamped half-open range with optional padding in whole items.</summary>
    /// <param name="count">Number of items.</param>
    /// <param name="extent">Finite positive length of one item.</param>
    /// <param name="offset">First coordinate of the visible interval, possibly outside the content.</param>
    /// <param name="length">Finite nonnegative length of the visible interval.</param>
    /// <param name="overscan">Extra items on each side.</param>
    /// <returns>Inclusive first and exclusive last index. An empty interval never requests items.</returns>
    public static (int Start, int End) Calculate(int count, double extent, double offset, double length, int overscan = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentOutOfRangeException.ThrowIfNegative(overscan);
        if (!(extent > 0 && double.IsFinite(count * extent)))
        {
            throw new ArgumentOutOfRangeException(nameof(extent));
        }

        if (!double.IsFinite(offset))
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        if (length < 0 || !double.IsFinite(offset + length))
        {
            throw new ArgumentOutOfRangeException(nameof(length));
        }

        if (count == 0 || length == 0)
        {
            return (0, 0);
        }

        double first = Math.Floor(offset / extent);
        double end = Math.Ceiling((offset + length) / extent);
        return ((int)Math.Clamp(first - overscan, 0, count), (int)Math.Clamp(end + overscan, 0, count));
    }
}
