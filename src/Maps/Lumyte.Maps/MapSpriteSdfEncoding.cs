namespace Lumyte.Maps;

/// <summary>Application-declared alpha SDF encoding; sprite JSON alone does not specify these values.</summary>
public sealed class MapSpriteSdfEncoding
{
    /// <summary>Initializes a new instance of the <see cref="MapSpriteSdfEncoding"/> class.</summary>
    /// <param name="distanceRange">Positive encoded distance range in source texels, at most256.</param>
    /// <param name="contour">Encoded zero-distance value strictly between zero and one.</param>
    public MapSpriteSdfEncoding(float distanceRange, float contour)
    {
        if (!float.IsFinite(distanceRange) || distanceRange <= 0 || distanceRange > 256)
        {
            throw new ArgumentOutOfRangeException(nameof(distanceRange));
        }

        if (!float.IsFinite(contour) || contour <= 0 || contour >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(contour));
        }

        DistanceRange = distanceRange;
        Contour = contour;
    }

    /// <summary>Gets the source-texel range multiplying sample-minus-contour.</summary>
    public float DistanceRange { get; }

    /// <summary>Gets the encoded zero-distance value.</summary>
    public float Contour { get; }
}
