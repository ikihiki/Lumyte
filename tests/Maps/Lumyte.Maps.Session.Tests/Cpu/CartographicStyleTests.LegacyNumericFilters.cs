using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Strict numeric legacy filter integration.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Legacy equality, membership and ordering accept every strict CLR numeric representation.</summary>
    /// <returns>Completed recording assertions.</returns>
    [Fact]
    public async Task LegacyNumericFiltersPreserveScalarTypesAsync()
    {
        object[] values = [(sbyte)7, (byte)7, (short)7, (ushort)7, 7, 7U, 7L, 7UL, 7f, 7d, 7m];
        string[] filters =
        [
            "[\"==\",\"value\",7]", "[\"!=\",\"value\",8]",
            "[\"in\",\"value\",6,7,8]", "[\"!in\",\"value\",6,8]",
            "[\">\",\"value\",6]", "[\">=\",\"value\",7]",
            "[\"<\",\"value\",8]", "[\"<=\",\"value\",7]",
        ];
        foreach (string filter in filters)
        {
            string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"roads\",\"type\":\"circle\",\"source\":\"osm\",\"source-layer\":\"roads\",\"filter\":" + filter + "}]}";
            MapStyle style = MapLibreStyle.Parse(json, "schema", "revision", "osm");
            foreach (object value in values)
            {
                Assert.True(await LegacyFilterRecordsAsync(style, value));
            }
        }
    }

    /// <summary>Legacy comparisons never coerce strings or booleans, overflow, or round decimal identifiers through double.</summary>
    /// <returns>Completed recording assertions.</returns>
    [Fact]
    public async Task LegacyNumericFilterBoundariesAsync()
    {
        const string Json = """
            {"version":8,"sources":{"osm":{"type":"vector"}},"layers":[
            {"id":"roads","type":"circle","source":"osm","source-layer":"roads","filter":["==","value",9007199254740993]}]}
            """;
        MapStyle style = MapLibreStyle.Parse(Json, "schema", "revision", "osm");
        foreach (object value in new object[] { "9007199254740993", true, double.NaN, double.PositiveInfinity, double.MaxValue, 9007199254740992m })
        {
            Assert.False(await LegacyFilterRecordsAsync(style, value));
        }

        Assert.True(await LegacyFilterRecordsAsync(style, 9007199254740993m));
        Assert.True(await LegacyFilterRecordsAsync(style, 9007199254740993UL));
        Assert.False(await LegacyFilterRecordsAsync(style, 9007199254740992d));
        MapStyle precise = MapLibreStyle.Parse(Json.Replace("9007199254740993", "1000000000000001", StringComparison.Ordinal), "schema", "revision", "osm");
        Assert.True(await LegacyFilterRecordsAsync(precise, 1000000000000001d));
        Assert.False(await LegacyFilterRecordsAsync(precise, 1000000000000000d));
    }

    private static async Task<bool> LegacyFilterRecordsAsync(MapStyle style, object value)
    {
        var point = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], [new("value", value)]);
        var content = new MapTileContent([new("roads", 1024, [point])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: content);
        return Record(scene.Map).Count > 1;
    }
}
