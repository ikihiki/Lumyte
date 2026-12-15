using System.Text;
using Lumyte.Maps.Mvt;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Original-source fractions survive bounded tile cuts, reentry and shared preparation capacities.</summary>
public sealed class GeoJsonLineTilePreparationTests
{
    /// <summary>Adjacent tiles meet at the original nonuniform source fraction, not a new local0..1 range.</summary>
    [Fact]
    public void AdjacentTilesAndOwnership()
    {
        byte[] input = Document("[[-90,-10],[0,-10],[30,-10]]");
        MapTileContent west = GeoJsonLineTilePreparation.Parse(input, new(1, 0, 1), new("clip"), "roads", "revision");
        MapTileContent east = GeoJsonLineTilePreparation.Parse(input, new(1, 1, 1), new("clip"), "roads", "revision");
        Array.Fill(input, (byte)0);
        MapTilePath a = Assert.Single(Assert.Single(west.Layers[0].Features).Paths);
        MapTilePath b = Assert.Single(Assert.Single(east.Layers[0].Features).Paths);
        Assert.Equal(7UL, west.Layers[0].Features[0].Id);
        Assert.Equal("Road", west.Layers[0].Features[0].Attributes[0].Value);
        Assert.Equal("revision", west.SourceRevision);
        Assert.Equal(GeoJsonLinePreparation.WorldExtent / 2, west.Layers[0].Extent);
        Assert.Equal((int)west.Layers[0].Extent, a.Points[^1].X);
        Assert.Equal(0, b.Points[0].X);
        Assert.Equal(a.Points[^1].Y, b.Points[0].Y);
        Assert.Equal(0.75, a.LineMetrics!.Progress[^1], 10);
        Assert.Equal(a.LineMetrics.Progress[^1], b.LineMetrics!.Progress[0]);
        Assert.Equal(a.LineMetrics.TotalProjectedLength, b.LineMetrics.TotalProjectedLength);
        Assert.False(a.LineMetrics.CoversCompleteComponent);
        Assert.False(b.LineMetrics.CoversCompleteComponent);
        Assert.True(west.PeakBuildBytes >= west.RetainedBytes);
    }

    /// <summary>Both cut endpoints interpolate from source fractions while internal vertices retain exact metrics.</summary>
    [Fact]
    public void BothEndpointsAndReentry()
    {
        byte[] input = Document("[[-135,-10],[-45,-10],[45,-10]]");
        MapTileContent content = GeoJsonLineTilePreparation.Parse(input, new(2, 1, 2), new("clip"), "roads");
        MapTilePath path = Assert.Single(content.Layers[0].Features[0].Paths);
        Assert.Equal(new double[] { 0.25, 0.5, 0.75 }, path.LineMetrics!.Progress);
        Assert.Equal(new[] { 0, (int)content.Layers[0].Extent / 2, (int)content.Layers[0].Extent }, path.Points.Select(point => point.X));
        MapTileContent reentry = GeoJsonLineTilePreparation.Parse(Document("[[-90,-10],[90,-10],[-90,-20]]"), new(1, 0, 1), new("clip"), "roads");
        Assert.Equal(2, reentry.Layers[0].Features[0].Paths.Length);
        MapTilePath first = reentry.Layers[0].Features[0].Paths[0];
        MapTilePath last = reentry.Layers[0].Features[0].Paths[1];
        Assert.True(first.LineMetrics!.Progress[^1] < last.LineMetrics!.Progress[0]);
        Assert.Equal(first.LineMetrics.TotalProjectedLength, last.LineMetrics.TotalProjectedLength);
    }

    /// <summary>World identity and wrapped-X tile selection retain metrics; missing/tangent geometry produces no feature.</summary>
    [Fact]
    public void IdentityWrapAndEmpty()
    {
        byte[] input = Document("[[-90,-10],[0,-10],[30,-10]]");
        MapTileContent source = GeoJsonLinePreparation.Parse(input, new("clip"), "roads");
        MapTileContent world = GeoJsonLineTilePreparation.Parse(input, new(0, 0, 0), new("clip"), "roads");
        Assert.Equal(source.Layers[0].Features[0].Paths[0].Points, world.Layers[0].Features[0].Paths[0].Points.ToArray());
        Assert.Equal(source.Layers[0].Features[0].Paths[0].LineMetrics!.Progress, world.Layers[0].Features[0].Paths[0].LineMetrics!.Progress);
        MapTileContent wrapped = GeoJsonLineTilePreparation.Parse(input, new(1, -1, 1), new("clip"), "roads");
        MapTileContent east = GeoJsonLineTilePreparation.Parse(input, new(1, 1, 1), new("clip"), "roads");
        Assert.Equal(east.Layers[0].Features[0].Paths[0].Points, wrapped.Layers[0].Features[0].Paths[0].Points.ToArray());
        Assert.Empty(GeoJsonLineTilePreparation.Parse(input, new(1, 0, 0), new("clip"), "roads").Layers[0].Features);
        Assert.Empty(GeoJsonLineTilePreparation.Parse(Document("[[-45,10],[0,0],[45,10]]"), new(1, 0, 1), new("clip"), "roads").Layers[0].Features);
    }

    /// <summary>Optional buffers preserve overlapping source ranges outside owner coordinates without changing extent.</summary>
    [Fact]
    public void BufferedRangesAndAdmission()
    {
        byte[] input = Document("[[-90,-10],[0,-10],[30,-10]]");
        int buffer = (int)(GeoJsonLinePreparation.WorldExtent / 32);
        MapTileContent west = GeoJsonLineTilePreparation.Parse(input, new(1, 0, 1), new("clip"), "roads", buffer: buffer);
        MapTileContent east = GeoJsonLineTilePreparation.Parse(input, new(1, 1, 1), new("clip"), "roads", buffer: buffer);
        MapTilePath a = west.Layers[0].Features[0].Paths[0];
        MapTilePath b = east.Layers[0].Features[0].Paths[0];
        Assert.Equal((int)west.Layers[0].Extent + buffer, a.Points[^1].X);
        Assert.Equal(-buffer, b.Points[0].X);
        Assert.True(a.LineMetrics!.Progress[^1] > 0.75);
        Assert.True(b.LineMetrics!.Progress[0] < 0.75);
        Assert.Equal(a.LineMetrics.TotalProjectedLength, b.LineMetrics.TotalProjectedLength);
        Assert.Throws<ArgumentOutOfRangeException>(() => GeoJsonLineTilePreparation.Parse(ReadOnlyMemory<byte>.Empty, new(1, 0, 1), new("clip"), "roads", buffer: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => GeoJsonLineTilePreparation.Parse(ReadOnlyMemory<byte>.Empty, new(1, 0, 1), new("clip"), "roads", buffer: (int)west.Layers[0].Extent + 1));
    }

    /// <summary>Source plus clipping use one cumulative preparation allowance, with exact-capacity and cancellation checks.</summary>
    [Fact]
    public void CumulativeCapacityAndStop()
    {
        byte[] input = Document("[[-90,-10],[0,-10],[30,-10]]");
        MapTileContent content = GeoJsonLineTilePreparation.Parse(input, new(1, 0, 1), new("clip"), "roads");
        int decoded = checked((int)content.PeakBuildBytes - input.Length);
        MapTileContent exact = GeoJsonLineTilePreparation.Parse(input, new(1, 0, 1), new("clip", maxDecodedBytes: decoded, maxReservationBytesPerTile: content.PeakBuildBytes), "roads");
        Assert.Equal(content.PeakBuildBytes, exact.PeakBuildBytes);
        Assert.Throws<InvalidDataException>(() => GeoJsonLineTilePreparation.Parse(input, new(1, 0, 1), new("clip", maxDecodedBytes: decoded - 1), "roads"));
        Assert.Throws<InvalidDataException>(() => GeoJsonLineTilePreparation.Parse(input, new(1, 0, 1), new("clip", maxReservationBytesPerTile: content.PeakBuildBytes - 1), "roads"));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => GeoJsonLineTilePreparation.Parse(input, new(1, 0, 1), new("clip"), "roads", cancellationToken: stop.Token));
    }

    /// <summary>Unsupported zoom and invalid Y reject before attempting to parse missing input.</summary>
    /// <param name="zoom">Target zoom.</param>
    /// <param name="y">Nonwrapped coordinate.</param>
    [Theory]
    [InlineData(-1, 0)]
    [InlineData(17, 0)]
    [InlineData(23, 0)]
    [InlineData(1, -1)]
    [InlineData(1, 2)]
    public void InvalidTileBeforeInput(int zoom, int y)
        => Assert.Throws<ArgumentOutOfRangeException>(() => GeoJsonLineTilePreparation.Parse(ReadOnlyMemory<byte>.Empty, new(zoom, 0, y), new("clip"), "roads"));

    private static byte[] Document(string coordinates) => Encoding.UTF8.GetBytes("{\"type\":\"FeatureCollection\",\"features\":[{\"type\":\"Feature\",\"id\":7,\"properties\":{\"name\":\"Road\"},\"geometry\":{\"type\":\"LineString\",\"coordinates\":" + coordinates + "}}]}");
}
