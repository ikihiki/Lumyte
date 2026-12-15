using System.Numerics;
using System.Runtime.InteropServices;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Maps;

/// <summary>Bounded smoothstep circle fades using existing native radial paint rather than offscreen images.</summary>
public sealed partial class MapStyleLayer
{
    /// <summary>Gets normalized inward circle fade width; zero retains the ordinary solid-circle path.</summary>
    public float CircleBlur { get; private set; }

    /// <summary>Gets optional strict numeric feature/camera blur, bounded to[0,64].</summary>
    public MapStyleExpression? CircleBlurExpression { get; private set; }

    /// <summary>Copies a solid circle pass with a bounded inward smoothstep fade.</summary>
    /// <param name="blur">Finite nonnegative normalized blur, at most64; one fades from center to edge.</param>
    /// <returns>A clone with a center-local radial fill/stroke paint and one opacity application per sample.</returns>
    public MapStyleLayer WithCircleBlur(float blur)
    {
        if (PointRadius is not { } radius || !float.IsFinite(blur) || blur < 0 || blur > 64)
        {
            throw new ArgumentOutOfRangeException(nameof(blur));
        }

        double outerRadius = (double)radius + CircleStrokeWidth;
        if (blur > 0 && outerRadius > 65536)
        {
            throw new NotSupportedException("Blurred circle outer radius must be at most65536.");
        }

        if (CircleBlur == 0 && Paint.Root is not SolidPaintNode2D)
        {
            throw new NotSupportedException("Circle blur currently requires a solid source paint.");
        }

        var clone = (MapStyleLayer)MemberwiseClone();
        clone.CircleBlurExpression = null;
        clone.CircleBlur = blur;
        if (blur == 0 || outerRadius == 0)
        {
            clone.Paint = PaintGraph2D.Solid(Color);
            return clone;
        }

        // A 64-interval piecewise-linear smoothstep has normalized alpha error at most3/(4*64^2).
        // Native gradients allow negative stop offsets, preserving blur>1 center attenuation.
        var stops = new List<ColorStop2D>(67);
        float boundary = (float)(radius / outerRadius);
        bool hasBoundary = radius > 0 && CircleStrokeWidth > 0;
        for (int index = 0; index <= 64; index++)
        {
            double amount = index / 64d;
            float offset = (1 - blur) + (blur * (float)amount);
            if (hasBoundary && offset == boundary)
            {
                continue;
            }

            double alpha = 1 - (amount * amount * (3 - (2 * amount)));
            SRgba<float> source = CircleStrokeWidth > 0 && (radius == 0 || offset >= boundary) ? CircleStrokeColor : Color;
            stops.Add(new(offset, new SRgba<float>(source.R, source.G, source.B, source.A * (float)alpha)));
        }

        if (hasBoundary)
        {
            double amount = Math.Clamp((boundary - (1 - blur)) / blur, 0, 1);
            float alpha = (float)(1 - (amount * amount * (3 - (2 * amount))));
            stops.Add(new(boundary, new SRgba<float>(Color.R, Color.G, Color.B, Color.A * alpha)));
            stops.Add(new(boundary, new SRgba<float>(CircleStrokeColor.R, CircleStrokeColor.G, CircleStrokeColor.B, CircleStrokeColor.A * alpha)));
        }

        // Stable ordering retains fill then stroke at the shared boundary, including negative stops.
        clone.Paint = hasBoundary
            ? PaintGraph2D.RadialGradient(Vector2.Zero, (float)outerRadius, stops.OrderBy(stop => stop.Offset).ToArray())
            : PaintGraph2D.RadialGradient(Vector2.Zero, (float)outerRadius, CollectionsMarshal.AsSpan(stops));
        return clone;
    }

    /// <summary>Copies a circle pass with strict numeric blur evaluated before recording.</summary>
    /// <param name="blur">Feature/camera normalized fade width in[0,64].</param>
    /// <returns>An immutable configuration sharing unrelated prepared resources.</returns>
    public MapStyleLayer WithCircleBlur(MapStyleExpression blur)
    {
        ArgumentNullException.ThrowIfNull(blur);
        if (PointRadius is null)
        {
            throw new ArgumentException("Circle blur requires a point-circle pass.", nameof(blur));
        }

        if (CircleBlur == 0 && Paint.Root is not SolidPaintNode2D)
        {
            throw new NotSupportedException("Circle blur currently requires a solid source paint.");
        }

        var clone = (MapStyleLayer)MemberwiseClone();
        clone.CircleBlur = 0;
        clone.CircleBlurExpression = blur;
        clone.Paint = PaintGraph2D.Solid(Color);
        return clone;
    }
}
