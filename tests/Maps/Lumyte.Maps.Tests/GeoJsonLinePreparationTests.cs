using System.Text;
using Lumyte.Maps.Mvt;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Source-wide projected line metrics, strict bounded GeoJSON and detached ownership.</summary>
public sealed class GeoJsonLinePreparationTests
{
    /// <summary>Metrics use unquantized projected distance, preserve typed properties and do not retain mutable UTF8.</summary>
    [Fact]
    public void SourceMetricsAndOwnership()
    {
        byte[] input = Document("[[-90,0],[-90,0],[0,0],[0,66.51326044311186]]", properties: "{\"name\":\"Road\",\"lanes\":2,\"large\":18446744073709551615,\"ratio\":1.5,\"bridge\":true}");
        MapTileContent content = GeoJsonLinePreparation.Parse(input, new("geo"), "roads", "revision");
        Array.Fill(input, (byte)0);
        Assert.Equal("revision", content.SourceRevision);
        Assert.True(content.RetainedBytes > 0);
        Assert.True(content.PeakBuildBytes >= content.RetainedBytes);
        MapTileLayer layer = Assert.Single(content.Layers);
        Assert.Equal(GeoJsonLinePreparation.WorldExtent, layer.Extent);
        MapTileFeature feature = Assert.Single(layer.Features);
        Assert.Equal(7UL, feature.Id);
        MapTilePath path = Assert.Single(feature.Paths);
        Assert.Equal(3, path.Points.Length);
        Assert.NotNull(path.LineMetrics);
        Assert.Equal(0.5, path.LineMetrics.TotalProjectedLength, 10);
        Assert.Equal(0.5, path.LineMetrics.Progress[1], 10);
        Assert.Equal(new double[] { 0, 0.5, 1 }, path.LineMetrics.Progress.Select(value => Math.Round(value, 8)));
        Assert.IsType<long>(feature.Attributes.Single(value => value.Name == "lanes").Value);
        Assert.IsType<ulong>(feature.Attributes.Single(value => value.Name == "large").Value);
        Assert.IsType<double>(feature.Attributes.Single(value => value.Name == "ratio").Value);
        Assert.Equal("Road", feature.Attributes.Single(value => value.Name == "name").Value);
    }

    /// <summary>Every multi-line component has an independent complete source metric before clipping.</summary>
    [Fact]
    public void MultiLineComponents()
    {
        byte[] input = Document("[[[0,0],[90,0]],[[0,0],[0,66.51326044311186]]]", "MultiLineString");
        MapTileFeature feature = GeoJsonLinePreparation.Parse(input, new("multi"), "roads").Layers[0].Features[0];
        Assert.Equal(2, feature.Paths.Length);
        Assert.All(feature.Paths, path =>
        {
            Assert.Equal(new double[] { 0, 1 }, path.LineMetrics!.Progress);
            Assert.Equal(0.25, path.LineMetrics.TotalProjectedLength, 10);
        });
        double[] fractions = [0, 0.5, 1];
        var metrics = new MapLineMetrics(fractions, 1);
        Array.Fill(fractions, 1);
        Assert.Equal(0, metrics.Progress[0]);
        Assert.True(metrics.CoversCompleteComponent);
        var clipped = new MapLineMetrics([0.25, 0.75], 1);
        Assert.False(clipped.CoversCompleteComponent);
        Assert.Equal(new double[] { 0.25, 0.75 }, clipped.Progress);
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapLineMetrics([-0.1, 1], 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapLineMetrics([0, 0, 1], 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapLineMetrics([0, 1], double.NaN));
        Assert.Null(new MapTilePath([new(0, 0), new(1, 1)], false).LineMetrics);
    }

    /// <summary>Malformed, unsupported or ambiguous coordinates cannot silently become partial source metrics.</summary>
    /// <param name="coordinates">Invalid line coordinates.</param>
    [Theory]
    [InlineData("[[0,0]]")]
    [InlineData("[[0,0],[0,0]]")]
    [InlineData("[[0,0],[180,90]]")]
    [InlineData("[[179,0],[-179,0]]")]
    [InlineData("[[0,0,1],[1,1,1]]")]
    [InlineData("[[0,0],[0.000000001,0]]")]
    public void InvalidCoordinates(string coordinates) =>
        Assert.Throws<InvalidDataException>(() => GeoJsonLinePreparation.Parse(Document(coordinates), new("invalid"), "roads"));

    /// <summary>Unsupported properties, IDs and duplicate JSON members fail instead of being omitted.</summary>
    [Fact]
    public void StrictSchema()
    {
        Assert.Throws<InvalidDataException>(() => GeoJsonLinePreparation.Parse(Document("[[0,0],[1,0]]", properties: "{\"x\":null}"), new("invalid"), "roads"));
        Assert.Throws<InvalidDataException>(() => GeoJsonLinePreparation.Parse(Document("[[0,0],[1,0]]", properties: "{\"x\":1,\"x\":2}"), new("invalid"), "roads"));
        string valid = Encoding.UTF8.GetString(Document("[[0,0],[1,0]]"));
        Assert.Throws<InvalidDataException>(() => GeoJsonLinePreparation.Parse(Encoding.UTF8.GetBytes(valid.Replace("\"id\":7", "\"id\":\"road\"", StringComparison.Ordinal)), new("invalid"), "roads"));
        Assert.Throws<InvalidDataException>(() => GeoJsonLinePreparation.Parse(Document("[[0,0],[1,0]]", "Point"), new("invalid"), "roads"));
        Assert.Throws<InvalidDataException>(() => GeoJsonLinePreparation.Parse(Encoding.UTF8.GetBytes(valid.Replace("\"id\":7", "\"crs\":{},\"id\":7", StringComparison.Ordinal)), new("invalid"), "roads"));
        Assert.Throws<InvalidDataException>(() => GeoJsonLinePreparation.Parse(Encoding.UTF8.GetBytes(valid.Replace("\"features\":[", "\"crs\":{},\"features\":[", StringComparison.Ordinal)), new("invalid"), "roads"));
    }

    /// <summary>Every declared input/retention/peak/attribute/feature/vertex cap is applied and cancellation returns no partial result.</summary>
    [Fact]
    public void CapacityAndCancellation()
    {
        byte[] input = Document("[[0,0],[1,0],[2,0]]", properties: "{\"name\":\"Highway\"}");
        MapTileContent content = GeoJsonLinePreparation.Parse(input, new("reference"), "roads");
        Assert.Throws<InvalidDataException>(() => GeoJsonLinePreparation.Parse(input, new("input", maxInputBytes: input.Length - 1), "roads"));
        Assert.Throws<InvalidDataException>(() => GeoJsonLinePreparation.Parse(input, new("decoded", maxDecodedBytes: 1024), "roads"));
        Assert.Throws<InvalidDataException>(() => GeoJsonLinePreparation.Parse(input, new("peak", maxReservationBytesPerTile: content.PeakBuildBytes - 1), "roads"));
        Assert.Throws<InvalidDataException>(() => GeoJsonLinePreparation.Parse(input, new("vertices", maxVertices: 2), "roads"));
        Assert.Throws<InvalidDataException>(() => GeoJsonLinePreparation.Parse(input, new("attributes", maxAttributeBytes: 3), "roads"));
        string two = Encoding.UTF8.GetString(input).Replace("}]}", "}," + Encoding.UTF8.GetString(input).Split("\"features\":[", StringSplitOptions.None)[1], StringComparison.Ordinal);
        Assert.Equal(2, GeoJsonLinePreparation.Parse(Encoding.UTF8.GetBytes(two), new("two"), "roads").Layers[0].Features.Length);
        Assert.Throws<InvalidDataException>(() => GeoJsonLinePreparation.Parse(Encoding.UTF8.GetBytes(two), new("features", maxFeatures: 1), "roads"));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => GeoJsonLinePreparation.Parse(input, new("cancel"), "roads", cancellationToken: stop.Token));
    }

    /// <summary>The maximum supported complete component succeeds, while the next coordinate rejects before construction.</summary>
    [Fact]
    public void ComponentVertexBoundary()
    {
        string coordinates = "[" + string.Join(",", Enumerable.Range(0, 1025).Select(index => "[" + (index / 1024d).ToString(System.Globalization.CultureInfo.InvariantCulture) + ",0]")) + "]";
        MapTilePath path = GeoJsonLinePreparation.Parse(Document(coordinates), new("maximum"), "roads").Layers[0].Features[0].Paths[0];
        Assert.Equal(1025, path.Points.Length);
        Assert.Equal(1025, path.LineMetrics!.Progress.Count);
        string excessive = coordinates[..^1] + ",[2,0]]";
        Assert.Throws<InvalidDataException>(() => GeoJsonLinePreparation.Parse(Document(excessive), new("excessive"), "roads"));
    }

    private static byte[] Document(string coordinates, string type = "LineString", string properties = "{}") =>
        Encoding.UTF8.GetBytes("{\"type\":\"FeatureCollection\",\"features\":[{\"type\":\"Feature\",\"id\":7,\"properties\":" + properties + ",\"geometry\":{\"type\":\"" + type + "\",\"coordinates\":" + coordinates + "}}]}");
}
