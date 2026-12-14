using Lumyte.Maps.Http;
using Lumyte.Maps.Mvt;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Offline regression coverage for the explicit OpenMapTiles subset.</summary>
public sealed class OpenMapTilesTests
{
    /// <summary>Selects base geometry with original names while leaving labels and POIs outside the subset.</summary>
    [Fact]
    public void SelectsBaseGeometryWithoutChangingFixtureSchema()
    {
        byte[] roads = MvtDecoderTests.Tile("transportation", 4096, [9, 0, 0, 10, 20, 20]);
        byte[] building = MvtDecoderTests.Tile("building", 4096, [9, 0, 0, 26, 20, 0, 0, 20, 19, 0, 15]);
        byte[] ignored = MvtDecoderTests.Tile("place", 4096, [9, 0, 0]);
        byte[] tile = [.. ignored, .. roads, .. building];
        Assert.Throws<InvalidDataException>(() => MvtDecoder.Decode(tile, new("fixture")));
        MapTileContent content = MvtDecoder.Decode(tile, new("openmaptiles"), "revision", MvtSchema.OpenMapTilesBaseGeometry);
        Assert.Equal(new[] { "transportation", "building" }, content.Layers.Select(layer => layer.Name));
        Assert.Equal("revision", content.SourceRevision);
        Assert.Throws<InvalidDataException>(() => MvtDecoder.Decode(tile, new("limit", maxDecodedBytes: 512), schema: MvtSchema.OpenMapTilesBaseGeometry));
        MapTileContent bounded = MvtDecoder.Decode(tile, new("exact", maxReservationBytesPerTile: content.PeakBuildBytes), "revision", schema: MvtSchema.OpenMapTilesBaseGeometry);
        Assert.Equal(content.PeakBuildBytes, bounded.PeakBuildBytes);
        Assert.Throws<InvalidDataException>(() => MvtDecoder.Decode(tile, new("short", maxReservationBytesPerTile: content.PeakBuildBytes - 1), "revision", MvtSchema.OpenMapTilesBaseGeometry));
    }

    /// <summary>Unknown-only data is empty, but selected layers still reject malformed geometry and duplicate layers.</summary>
    [Fact]
    public void SelectedLayersRetainStrictValidation()
    {
        byte[] area = MvtDecoderTests.Tile("transportation", 4096, [9, 0, 0, 26, 20, 0, 0, 20, 19, 0, 15], geometryType: 3);
        Assert.Equal(MapGeometryType.Polygon, MvtDecoder.Decode(area, new("test"), schema: MvtSchema.OpenMapTilesBaseGeometry).Layers[0].Features[0].GeometryType);
        byte[] ignored = MvtDecoderTests.Tile("place", 4096, [9, 0, 0]);
        Assert.Empty(MvtDecoder.Decode(ignored, new("test"), schema: MvtSchema.OpenMapTilesBaseGeometry).Layers);
        byte[] broken = MvtDecoderTests.Tile("transportation", 4096, [9, 0]);
        Assert.Throws<InvalidDataException>(() => MvtDecoder.Decode(broken, new("test"), schema: MvtSchema.OpenMapTilesBaseGeometry));
        byte[] valid = MvtDecoderTests.Tile("transportation", 4096, [9, 0, 0, 10, 20, 20]);
        Assert.Throws<InvalidDataException>(() => MvtDecoder.Decode([.. valid, .. valid], new("test"), schema: MvtSchema.OpenMapTilesBaseGeometry));
        Assert.Throws<ArgumentOutOfRangeException>(() => MvtDecoder.Decode(valid, new("test"), schema: (MvtSchema)123));
    }

    /// <summary>HTTP and local resource IDs and variants separate incompatible decoder schemas.</summary>
    [Fact]
    public void SchemaIsPartOfSharedResourceIdentity()
    {
        var id = new MapTileId(0, 0, 0);
        var scope = new Uri("https://example.invalid/tiles/");
        var policy = new HttpMvtPolicy(scope, "public");
        var endpoints = new Dictionary<MapTileId, Uri> { [id] = new(scope, "0/0/0.pbf") };
        var profile = new MapTileLoadProfile("test");
        var fixture = new HttpMvtRegistration("dataset", "version", profile, policy, endpoints);
        var open = new HttpMvtRegistration("dataset", "version", profile, policy, endpoints, MvtSchema.OpenMapTilesBaseGeometry);
        Assert.NotEqual(fixture.GetKey(id).Address.Id, open.GetKey(id).Address.Id);
        Assert.NotEqual(fixture.GetKey(id).Address.Variant, open.GetKey(id).Address.Variant);
        Assert.Equal(MvtSchema.OpenMapTilesBaseGeometry, open.Mvt.Schema);
        var same = new HttpMvtRegistration("dataset", "version", profile, policy, endpoints, MvtSchema.OpenMapTilesBaseGeometry);
        Assert.Equal(open.GetKey(id), same.GetKey(id));
    }
}
