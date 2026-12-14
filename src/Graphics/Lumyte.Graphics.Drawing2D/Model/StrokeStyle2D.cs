namespace Lumyte.Graphics.Drawing2D;

/// <summary>Describes a stroke in logical coordinates.</summary>
public sealed record StrokeStyle2D
{
    /// <summary>Gets the coordinate space used to evaluate width and joins.</summary>
    public StrokeMetricSpace2D MetricSpace { get; init; }

    /// <summary>Gets the finite positive stroke width.</summary>
    public float Width { get; init; } = 1;

    /// <summary>Gets the bounded logical-pixel half-width of an approximate smooth edge ramp, default zero.</summary>
    /// <remarks>Sixteen weighted width masks compose once before paint; this is not a Gaussian convolution.</remarks>
    public float EdgeSoftness { get; init; }

    /// <summary>Gets the open-end cap style.</summary>
    public LineCap2D Cap { get; init; } = LineCap2D.Butt;

    /// <summary>Gets the join style.</summary>
    public LineJoin2D Join { get; init; } = LineJoin2D.Miter;

    /// <summary>Gets the finite miter limit, at least one; longer joins become bevels.</summary>
    public float MiterLimit { get; init; } = 4;

    /// <summary>Gets the finite nonnegative round-to-miter ratio threshold; zero preserves round joins.</summary>
    /// <remarks>Only round joins are affected. Converted joins use this threshold independently of the ordinary miter limit.</remarks>
    public float RoundLimit { get; init; }
}
