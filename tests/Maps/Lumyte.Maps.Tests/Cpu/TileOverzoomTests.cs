using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Buffered integer geometry, immutable topology, revision and preparation limits.</summary>
public sealed class TileOverzoomTests
{
    /// <summary>Descendant projection preserves rings, IDs, attributes, extent and unclipped buffer points.</summary>
    [Fact]
    public void GeometryAndIdentity()
    {
        MapTileContent original = Content();
        MapTileContent result = MapTileOverzoom.Project(original, new(0, 0, 0), new(1, 1, 1), new("p"));
        MapTileFeature feature = Assert.Single(Assert.Single(result.Layers).Features);
        Assert.Equal(new MapPoint(0, 0), feature.Paths[0].Points[0]);
        Assert.Equal(new MapPoint(-1044, -1024), feature.Paths[0].Points[1]);
        Assert.Equal(new MapPoint(1176, 1176), feature.Paths[0].Points[2]);
        Assert.True(feature.Paths[1].IsHole);
        Assert.Equal(1UL, feature.Id);
        Assert.Equal(original.Layers[0].Features[0].Attributes, feature.Attributes);
        Assert.Equal(new MapPoint(512, 512), original.Layers[0].Features[0].Paths[0].Points[0]);
        Assert.Equal(1024U, result.Layers[0].Extent);
        Assert.True(result.RetainedBytes > original.RetainedBytes);
        Assert.True(result.PeakBuildBytes > original.PeakBuildBytes);
        Assert.Equal(result.SourceRevision, MapTileOverzoom.Project(original, new(0, 0, 0), new(1, -1, 1), new("p")).SourceRevision);
        Assert.NotEqual(result.SourceRevision, MapTileOverzoom.Project(original, new(0, 0, 0), new(1, 0, 1), new("p")).SourceRevision);
    }

    /// <summary>Unrelated ancestry, excessive scale, overflow and resource excess reject before geometry allocation.</summary>
    [Fact]
    public void LimitsAndStop()
    {
        MapTileContent input = Content();
        Assert.Throws<ArgumentException>(() => MapTileOverzoom.Project(input, new(1, 1, 1), new(2, 0, 0), new("p")));
        Assert.Throws<ArgumentException>(() => MapTileOverzoom.Project(input, new(0, 0, 0), new(9, 0, 0), new("p")));
        Assert.Throws<InvalidOperationException>(() => MapTileOverzoom.Project(Content(int.MaxValue), new(0, 0, 0), new(1, 0, 0), new("p")));
        Assert.Throws<InvalidOperationException>(() => MapTileOverzoom.Project(input, new(0, 0, 0), new(1, 0, 0), new("p", maxDecodedBytes: 1)));
        Assert.Throws<InvalidOperationException>(() => MapTileOverzoom.Project(input, new(0, 0, 0), new(1, 0, 0), new("p", maxReservationBytesPerTile: 1)));
        Assert.Throws<InvalidOperationException>(() => MapTileOverzoom.Project(input, new(0, 0, 0), new(1, 0, 0), new("p", maxVertices: 1)));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => MapTileOverzoom.Project(input, new(0, 0, 0), new(1, 0, 0), new("p"), stop.Token));
    }

    private static MapTileContent Content(int x = 512) => new(
        [new("land", 1024, [new(1, MapGeometryType.Polygon, [new([new(x, 512), new(-10, 0), new(1100, 1100)], false), new([new(600, 600), new(650, 600), new(650, 650)], true)], [new("name", "Park")])])],
        "v1",
        4096,
        8192);
}
