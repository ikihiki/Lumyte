namespace Lumyte.Maps;

/// <summary>Explicit cumulative CPU generation and atlas capacity for owned outline-to-field preparation.</summary>
public sealed class MapTextDistanceAtlasOptions
{
    /// <summary>Initializes a new instance of the <see cref="MapTextDistanceAtlasOptions"/> class.</summary>
    /// <param name="width">Atlas width4..4096.</param>
    /// <param name="height">Atlas height4..4096.</param>
    /// <param name="pixelsPerUnit">Source resolution in(0,8].</param>
    /// <param name="distanceRange">Owned generator distance span in(0,256]; zero contour is0.5.</param>
    /// <param name="maxFieldDimension">Conservative per-outline image limit from1 to2048.</param>
    /// <param name="maxPreparationBytes">Positive pixels plus cumulative generator/path/metadata/scratch charges, excluding source outlines and GPU storage.</param>
    public MapTextDistanceAtlasOptions(int width, int height, float pixelsPerUnit = 1, float distanceRange = 8, int maxFieldDimension = 512, long maxPreparationBytes = 64 * 1024 * 1024)
    {
        if (width is < 4 or > 4096 || height is < 4 or > 4096 || !float.IsFinite(pixelsPerUnit) || pixelsPerUnit <= 0 || pixelsPerUnit > 8 || !float.IsFinite(distanceRange) || distanceRange <= 0 || distanceRange > 256 || maxFieldDimension is < 1 or > 2048 || maxPreparationBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        Width = width;
        Height = height;
        PixelsPerUnit = pixelsPerUnit;
        DistanceRange = distanceRange;
        MaxFieldDimension = maxFieldDimension;
        MaxPreparationBytes = maxPreparationBytes;
    }

    /// <summary>Gets atlas width.</summary>
    public int Width { get; }

    /// <summary>Gets atlas height.</summary>
    public int Height { get; }

    /// <summary>Gets source texels per logical unit.</summary>
    public float PixelsPerUnit { get; }

    /// <summary>Gets the owned generator's encoded distance span.</summary>
    public float DistanceRange { get; }

    /// <summary>Gets the per-field conservative dimension cap.</summary>
    public int MaxFieldDimension { get; }

    /// <summary>Gets the cumulative preparation charge cap.</summary>
    public long MaxPreparationBytes { get; }
}
