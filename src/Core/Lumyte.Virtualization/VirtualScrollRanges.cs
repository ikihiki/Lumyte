namespace Lumyte.Virtualization;

/// <summary>Symmetric margins in content coordinates, measured from the visible rectangle on each side.</summary>
/// <param name="PreloadX">Horizontal preparation distance.</param>
/// <param name="PreloadY">Vertical preparation distance.</param>
/// <param name="RetentionX">Horizontal retention distance, at least the preparation distance.</param>
/// <param name="RetentionY">Vertical retention distance, at least the preparation distance.</param>
public readonly record struct VirtualScrollRanges(double PreloadX, double PreloadY, double RetentionX, double RetentionY)
{
    /// <summary>Creates margins only along the list's scrolling axis.</summary>
    /// <param name="preload">Preparation distance on either side.</param>
    /// <param name="retention">Retention distance on either side.</param>
    /// <param name="axis">Scrolling direction.</param>
    /// <returns>The list margins.</returns>
    public static VirtualScrollRanges ForList(double preload, double retention, VirtualAxis axis = VirtualAxis.Vertical) => axis switch
    {
        VirtualAxis.Vertical => new(0, preload, 0, retention),
        VirtualAxis.Horizontal => new(preload, 0, retention, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(axis)),
    };

    /// <summary>Builds the nested view, suppressing demand while the viewport has no area.</summary>
    /// <param name="visible">The finite visible rectangle.</param>
    /// <returns>The view to pass to the viewport.</returns>
    public VirtualView CreateView(VirtualBounds visible)
    {
        if (!visible.IsValid)
        {
            throw new ArgumentOutOfRangeException(nameof(visible));
        }

        if (!(PreloadX >= 0 && PreloadY >= 0 && RetentionX >= PreloadX && RetentionY >= PreloadY
            && double.IsFinite(RetentionX) && double.IsFinite(RetentionY)))
        {
            throw new ArgumentException("Preparation and retention margins must be nonnegative, nested and finite.");
        }

        return visible.Width == 0 || visible.Height == 0
            ? new(visible, visible, visible)
            : new(visible, visible.Inflate(PreloadX, PreloadY), visible.Inflate(RetentionX, RetentionY));
    }
}
