using System.Numerics;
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
    /// <returns>A clone with a center-local radial paint. Stroke combinations are currently unsupported for positive blur.</returns>
    public MapStyleLayer WithCircleBlur(float blur)
    {
        if (PointRadius is not { } radius || !float.IsFinite(blur) || blur < 0 || blur > 64)
        {
            throw new ArgumentOutOfRangeException(nameof(blur));
        }

        if (blur > 0 && (CircleStrokeWidth > 0 || radius > 65536))
        {
            throw new NotSupportedException("Blurred circles currently require no stroke and radius at most65536.");
        }

        if (CircleBlur == 0 && Paint.Root is not SolidPaintNode2D)
        {
            throw new NotSupportedException("Circle blur currently requires a solid source paint.");
        }

        var clone = (MapStyleLayer)MemberwiseClone();
        clone.CircleBlurExpression = null;
        clone.CircleBlur = blur;
        if (blur == 0 || radius == 0)
        {
            clone.Paint = PaintGraph2D.Solid(Color);
            return clone;
        }

        // A 64-interval piecewise-linear smoothstep has normalized alpha error at most3/(4*64^2).
        // Native gradients allow negative stop offsets, preserving blur>1 center attenuation.
        var stops = new ColorStop2D[65];
        for (int index = 0; index < stops.Length; index++)
        {
            double amount = index / 64d;
            double alpha = 1 - (amount * amount * (3 - (2 * amount)));
            stops[index] = new((1 - blur) + (blur * (float)amount), new SRgba<float>(Color.R, Color.G, Color.B, Color.A * (float)alpha));
        }

        clone.Paint = PaintGraph2D.RadialGradient(Vector2.Zero, radius, stops);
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
