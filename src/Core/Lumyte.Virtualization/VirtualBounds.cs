namespace Lumyte.Virtualization;

/// <summary>A half-open rectangle in double precision content coordinates.</summary>
/// <param name="X">The left coordinate.</param>
/// <param name="Y">The top coordinate.</param>
/// <param name="Width">The nonnegative width.</param>
/// <param name="Height">The nonnegative height.</param>
public readonly record struct VirtualBounds(double X, double Y, double Width, double Height)
{
    /// <summary>Gets a value indicating whether all coordinates and endpoints are finite.</summary>
    public bool IsValid => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Width) && double.IsFinite(Height)
        && Width >= 0 && Height >= 0 && double.IsFinite(X + Width) && double.IsFinite(Y + Height);

    /// <summary>Tests half-open intersection, excluding empty rectangles.</summary>
    /// <param name="other">The other bounds.</param>
    /// <returns>Whether the interiors intersect.</returns>
    public bool Intersects(VirtualBounds other) => Width > 0 && Height > 0 && other.Width > 0 && other.Height > 0
        && X < other.X + other.Width && other.X < X + Width && Y < other.Y + other.Height && other.Y < Y + Height;

    /// <summary>Tests full containment.</summary>
    /// <param name="other">The inner bounds.</param>
    /// <returns>Whether this rectangle contains the other.</returns>
    public bool Contains(VirtualBounds other) => X <= other.X && Y <= other.Y
        && X + Width >= other.X + other.Width && Y + Height >= other.Y + other.Height;

    /// <summary>Expands each side by finite nonnegative distances.</summary>
    /// <param name="horizontal">The horizontal distance.</param>
    /// <param name="vertical">The vertical distance.</param>
    /// <returns>The expanded rectangle.</returns>
    public VirtualBounds Inflate(double horizontal, double vertical)
    {
        var result = new VirtualBounds(X - horizontal, Y - vertical, Width + (2 * horizontal), Height + (2 * vertical));
        return horizontal >= 0 && vertical >= 0 && result.IsValid ? result : throw new ArgumentOutOfRangeException(nameof(horizontal));
    }
}
