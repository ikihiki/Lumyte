namespace Lumyte.Maps;

/// <summary>Immutable source-component Mercator arclength, preserving source fractions through clipping or quantization.</summary>
public sealed class MapLineMetrics
{
    /// <summary>Schema for explicit prepared GeoJSON line sources; ordinary MVT never implies these metrics.</summary>
    public const string PreparedGeoJsonSchemaId = "lumyte.geojson.lines.v1";

    /// <summary>Initializes a new instance of the <see cref="MapLineMetrics"/> class with a bounded copied snapshot.</summary>
    /// <param name="progress">Two to1025 strictly increasing source fractions in [0,1]; clipped pieces retain their original range.</param>
    /// <param name="totalProjectedLength">Finite positive length in normalized Mercator world units.</param>
    public MapLineMetrics(ReadOnlySpan<double> progress, double totalProjectedLength)
    {
        if (progress.Length is < 2 or > 1025 || progress[0] < 0 || progress[^1] > 1 || !double.IsFinite(totalProjectedLength) || totalProjectedLength <= 0 || totalProjectedLength > 2048)
        {
            throw new ArgumentOutOfRangeException(nameof(progress));
        }

        double previous = -1;
        foreach (double value in progress)
        {
            if (!double.IsFinite(value) || value <= previous || value > 1)
            {
                throw new ArgumentOutOfRangeException(nameof(progress));
            }

            previous = value;
        }

        Progress = Array.AsReadOnly(progress.ToArray());
        TotalProjectedLength = totalProjectedLength;
    }

    /// <summary>Gets copied fractions corresponding one-to-one to the original source path vertices.</summary>
    public IReadOnlyList<double> Progress { get; }

    /// <summary>Gets a value indicating whether this path covers the complete source-component fraction range.</summary>
    public bool CoversCompleteComponent => Progress[0] == 0 && Progress[^1] == 1;

    /// <summary>Gets total source-component distance in normalized Mercator world units, not ground meters.</summary>
    public double TotalProjectedLength { get; }
}
