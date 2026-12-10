namespace Lumyte.Graphics.Drawing2D;

/// <summary>Selects where the stroke width and joins are evaluated.</summary>
public enum StrokeMetricSpace2D
{
    /// <summary>Evaluates the stroke in the path's local coordinates.</summary>
    Local,

    /// <summary>Evaluates after content placement, before the parent canvas transform.</summary>
    ContentParent,
}
