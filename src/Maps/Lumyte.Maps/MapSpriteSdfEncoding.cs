namespace Lumyte.Maps;

/// <summary>Application-declared alpha SDF encoding; sprite JSON alone does not specify these values.</summary>
public sealed class MapSpriteSdfEncoding
{
    /// <summary>Initializes a new instance of the <see cref="MapSpriteSdfEncoding"/> class.</summary>
    /// <param name="distanceRange">Positive encoded distance range in source texels, at most256.</param>
    /// <param name="contour">Encoded zero-distance value strictly between zero and one.</param>
    public MapSpriteSdfEncoding(float distanceRange, float contour)
        : this(distanceRange, contour, 0)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="MapSpriteSdfEncoding"/> class with verified outward padding.</summary>
    /// <param name="distanceRange">Positive source-texel range at most256.</param>
    /// <param name="contour">Encoded zero-distance value strictly within(0,1).</param>
    /// <param name="haloPadding">Application-verified outward clearance in source texels, less than contour times range.</param>
    public MapSpriteSdfEncoding(float distanceRange, float contour, float haloPadding)
    {
        if (!float.IsFinite(distanceRange) || distanceRange <= 0 || distanceRange > 256)
        {
            throw new ArgumentOutOfRangeException(nameof(distanceRange));
        }

        if (!float.IsFinite(contour) || contour <= 0 || contour >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(contour));
        }

        if (!float.IsFinite(haloPadding) || haloPadding < 0 || (haloPadding > 0 && haloPadding >= distanceRange * contour))
        {
            throw new ArgumentOutOfRangeException(nameof(haloPadding));
        }

        HaloPadding = haloPadding;
        DistanceRange = distanceRange;
        Contour = contour;
    }

    /// <summary>Gets the source-texel range multiplying sample-minus-contour.</summary>
    public float DistanceRange { get; }

    /// <summary>Gets the encoded zero-distance value.</summary>
    public float Contour { get; }

    /// <summary>Gets application-verified outward source-texel clearance; zero forbids positive halo expansion.</summary>
    public float HaloPadding { get; }
}
