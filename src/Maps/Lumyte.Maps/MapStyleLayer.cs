using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps;

/// <summary>An immutable ordered paint layer for a named MVT layer.</summary>
public sealed class MapStyleLayer
{
    /// <summary>Initializes a new instance of the <see cref="MapStyleLayer"/> class.</summary>
    /// <param name="sourceLayer">Schema layer name.</param>
    /// <param name="color">Straight-alpha sRGB paint.</param>
    /// <param name="stroke">Stroke settings; null fills polygons.</param>
    /// <param name="pointRadius">Point circle radius in logical pixels; null selects paths.</param>
    public MapStyleLayer(string sourceLayer, SRgba<float> color, StrokeStyle2D? stroke = null, float? pointRadius = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceLayer);
        _ = PaintGraph2D.Solid(color);
        if (stroke is not null && (!float.IsFinite(stroke.Width) || stroke.Width <= 0
            || !float.IsFinite(stroke.MiterLimit) || stroke.MiterLimit < 1
            || !Enum.IsDefined(stroke.Cap) || !Enum.IsDefined(stroke.Join)))
        {
            throw new ArgumentOutOfRangeException(nameof(stroke));
        }

        if (pointRadius is { } radius && (!float.IsFinite(radius) || radius <= 0 || !float.IsFinite(radius * 2)))
        {
            throw new ArgumentOutOfRangeException(nameof(pointRadius));
        }

        if (pointRadius is not null && stroke is not null)
        {
            throw new ArgumentException("Point circles cannot also specify a path stroke.", nameof(stroke));
        }

        PointRadius = pointRadius;
        SourceLayer = sourceLayer;
        Color = color;
        Stroke = stroke;
    }

    /// <summary>Gets the prepared label style, or null for geometry passes.</summary>
    public MapLabelStyle? Label { get; private init; }

    /// <summary>Gets the point circle radius in logical pixels, or null for path rendering.</summary>
    public float? PointRadius { get; }

    /// <summary>Gets the source layer name.</summary>
    public string SourceLayer { get; }

    /// <summary>Gets the paint.</summary>
    public SRgba<float> Color { get; }

    /// <summary>Gets the immutable stroke, or null for fills.</summary>
    public StrokeStyle2D? Stroke { get; }

    /// <summary>Creates an ordered horizontal point-label pass using prepared outline paints.</summary>
    /// <param name="sourceLayer">Point source layer, normally poi.</param>
    /// <param name="labels">Immutable prepared label catalog.</param>
    /// <returns>A label-only style pass.</returns>
    public static MapStyleLayer Labels(string sourceLayer, MapLabelStyle labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        return new MapStyleLayer(sourceLayer, default) { Label = labels };
    }
}
