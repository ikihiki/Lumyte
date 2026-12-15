using Lumyte.Maps.Http;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Finite TileJSON expansion and existing transport-policy boundaries.</summary>
public sealed class TileJsonTests
{
    private static readonly Uri _document = new("https://example.test/maps/source.json");
    private static readonly HttpMvtPolicy _policy = new(new("https://example.test/maps/"), "public", maxEntries: 2);

    /// <summary>Relative templates preserve attribution, wrapped XYZ identities, TMS rows and content versions.</summary>
    [Fact]
    public void MetadataAndRegistration()
    {
        const string Json = """{"tilejson":"3.0.0","tiles":["data/{z}/{x}/{y}.pbf"],"minzoom":1,"maxzoom":14,"scheme":"tms","attribution":"Map data"}""";
        var manifest = MapLibreTileJson.Parse(Json, _document, _policy);
        Assert.Equal("Map data", manifest.Attribution);
        Assert.Equal(new Uri("https://example.test/maps/data/2/3/2.pbf"), manifest.GetTileUri(new(2, -1, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => manifest.GetTileUri(new(0, 0, 0)));
        HttpMvtRegistration first = manifest.CreateRegistration("map", "v1", new("p"), [new(2, -1, 1)]);
        HttpMvtRegistration same = manifest.CreateRegistration("map", "v1", new("p"), [new(2, 3, 1)]);
        Assert.Equal(first.GetKey(new(2, 3, 1)), same.GetKey(new(2, 3, 1)));
        var changed = MapLibreTileJson.Parse(Json.Replace("Map data", "Updated", StringComparison.Ordinal), _document, _policy);
        HttpMvtRegistration revised = changed.CreateRegistration("map", "v1", new("p"), [new(2, 3, 1)]);
        Assert.NotEqual(first.GetKey(new(2, 3, 1)), revised.GetKey(new(2, 3, 1)));
    }

    /// <summary>Unsafe templates reject before requests or registration.</summary>
    /// <param name="template">Unsafe URL template.</param>
    [Theory]
    [InlineData("https://evil.test/maps/{z}/{x}/{y}.pbf")]
    [InlineData("../outside/{z}/{x}/{y}.pbf")]
    [InlineData("data/{z}/{x}/{y}.pbf?token=secret")]
    [InlineData("https://user:pass@example.test/maps/{z}/{x}/{y}.pbf")]
    [InlineData("data/{z}/{x}/{y}/{quadkey}.pbf")]
    public void RejectsUnsafeTemplates(string template)
    {
        string json = "{\"tilejson\":\"3.0.0\",\"tiles\":[\"" + template + "\"]}";
        Exception? error = Record.Exception(() => MapLibreTileJson.Parse(json, _document, _policy));
        Assert.True(error is InvalidOperationException or NotSupportedException);
    }

    /// <summary>Resolved URI capacity includes the base scope, not just the raw template text.</summary>
    [Fact]
    public void ResolvedUriLimits()
    {
        string template = new string('a', 2025) + "/{z}/{x}/{y}";
        string json = "{\"tilejson\":\"3.0.0\",\"tiles\":[\"" + template + "\"]}";
        Assert.Throws<ArgumentException>(() => MapLibreTileJson.Parse(json, _document, _policy));
        Assert.Throws<ArgumentException>(() => MapLibreTileJson.Parse("""{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}"]}""", new Uri("https://example.test/maps/" + new string('a', 2048)), _policy));
    }

    /// <summary>Enumeration is finite, normalized and cancellable.</summary>
    [Fact]
    public void LimitsAndCancellation()
    {
        var manifest = MapLibreTileJson.Parse("""{"tilejson":"2.2.0","tiles":["{z}/{x}/{y}.pbf"]}""", _document, _policy);
        Assert.Throws<InvalidOperationException>(() => manifest.CreateRegistration("map", "v1", new("p"), [new(2, 0, 0), new(2, 1, 0), new(2, 2, 0)]));
        Assert.Throws<ArgumentException>(() => manifest.CreateRegistration("map", "v1", new("p"), [new(2, -1, 0), new(2, 3, 0)]));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => manifest.CreateRegistration("map", "v1", new("p"), [new(0, 0, 0)], stop.Token));
        Assert.Throws<ArgumentException>(() => MapLibreTileJson.Parse(new string(' ', 262145), _document, _policy));
    }

    /// <summary>Coverage distinguishes ordinary and antimeridian bounds without requesting tiles.</summary>
    [Fact]
    public void GeographicCoverage()
    {
        var manifest = MapLibreTileJson.Parse("""{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}"],"bounds":[10,10,80,80],"minzoom":1}""", _document, _policy);
        Assert.True(manifest.CoversTile(new(2, 2, 1)));
        Assert.False(manifest.CoversTile(new(2, 1, 1)));
        Assert.False(manifest.CoversTile(new(2, 2, 2)));
        Assert.False(manifest.CoversTile(new(0, 0, 0)));
        Assert.True(manifest.CoversTile(new(2, 6, 1)));
        var crossing = MapLibreTileJson.Parse("""{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}"],"bounds":[170,-20,-170,20]}""", _document, _policy);
        Assert.True(crossing.CoversTile(new(2, 0, 1)));
        Assert.True(crossing.CoversTile(new(2, 3, 1)));
        Assert.False(crossing.CoversTile(new(2, 1, 1)));
        Assert.True(crossing.CoversTile(new(0, 0, 0)));
        var world = MapLibreTileJson.Parse("""{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}"]}""", _document, _policy);
        Assert.True(world.CoversTile(new(22, 0, 0)));
        Assert.Equal(new double[] { -180, -90, 180, 90 }, world.Bounds);
    }

    /// <summary>Coverage filtering retains exact route identity and limits excluded input enumeration.</summary>
    [Fact]
    public void CoveredRegistration()
    {
        var manifest = MapLibreTileJson.Parse("""{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}"],"bounds":[10,10,80,80],"minzoom":1}""", _document, _policy);
        HttpMvtRegistration filtered = manifest.CreateCoveredRegistration("map", "v1", new("p"), [new(2, 1, 1), new(2, 6, 1)]);
        HttpMvtRegistration expected = manifest.CreateRegistration("map", "v1", new("p"), [new(2, 2, 1)]);
        Assert.Equal(expected.GetKey(new(2, 2, 1)), filtered.GetKey(new(2, 2, 1)));
        Assert.Throws<InvalidOperationException>(() => manifest.CreateCoveredRegistration("map", "v1", new("p"), [new(0, 0, 0), new(0, 0, 0), new(0, 0, 0)]));
        Assert.Throws<ArgumentException>(() => manifest.CreateCoveredRegistration("map", "v1", new("p"), [new(2, 2, 1), new(2, 6, 1)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => manifest.CreateCoveredRegistration("map", "v1", new("p"), [new(2, 2, -1)]));
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        Assert.Throws<OperationCanceledException>(() => manifest.CreateCoveredRegistration("map", "v1", new("p"), [new(2, 2, 1)], stop.Token));
    }

    /// <summary>Source schemas remain copied, ordinal and advisory rather than filtering decoded content.</summary>
    [Fact]
    public void VectorLayerSchemas()
    {
        var manifest = MapLibreTileJson.Parse("""{"tilejson":"3.0.0","tiles":["{z}/{x}/{y}"],"minzoom":2,"maxzoom":12,"vector_layers":[{"id":"roads","description":"Road network","fields":{"name":"String","lanes":"Number","bridge":"Boolean"}},{"id":"Roads","fields":{},"minzoom":4,"maxzoom":10}]}""", _document, _policy);
        Assert.Equal(2, manifest.VectorLayers.Count);
        MapLibreVectorLayer roads = manifest.VectorLayers[0];
        Assert.Equal("roads", roads.Id);
        Assert.Equal("Road network", roads.Description);
        Assert.Equal(2, roads.MinZoom);
        Assert.Equal(12, roads.MaxZoom);
        Assert.Equal("String", roads.Fields["name"]);
        Assert.Equal("Number", roads.Fields["lanes"]);
        Assert.Equal("Boolean", roads.Fields["bridge"]);
        Assert.Equal(4, manifest.VectorLayers[1].MinZoom);
        Assert.Empty(MapLibreTileJson.Parse("""{"tilejson":"2.2.0","tiles":["{z}/{x}/{y}"]}""", _document, _policy).VectorLayers);
        Assert.Throws<NotSupportedException>(() => ((IDictionary<string, string>)roads.Fields).Add("mutated", "String"));
    }

    /// <summary>Layer, field and string capacities bound retained metadata.</summary>
    [Fact]
    public void VectorLayerSchemaLimits()
    {
        string fields = string.Join(",", Enumerable.Range(0, 257).Select(i => "\"f" + i + "\":\"String\""));
        RejectsVectorLayerSchemas("[{\"id\":\"a\",\"fields\":{" + fields + "}}]");
        string layers = string.Join(",", Enumerable.Range(0, 257).Select(i => "{\"id\":\"l" + i + "\",\"fields\":{}}"));
        RejectsVectorLayerSchemas("[" + layers + "]");
        RejectsVectorLayerSchemas("[{\"id\":\"" + new string('a', 257) + "\",\"fields\":{}}]");
        RejectsVectorLayerSchemas("[{\"id\":\"a\",\"description\":\"" + new string('a', 4097) + "\",\"fields\":{}}]");
    }

    /// <summary>Schema errors reject before resource registration or network acquisition.</summary>
    /// <param name="schemas">Malformed layer schemas.</param>
    [Theory]
    [InlineData("{}")]
    [InlineData("""[{"id":"","fields":{}}]""")]
    [InlineData("""[{"id":"a","fields":{}},{"id":"a","fields":{}}]""")]
    [InlineData("""[{"id":"a","fields":{"v":"Object"}}]""")]
    [InlineData("""[{"id":"a","fields":{"v":"String","v":"Number"}}]""")]
    [InlineData("""[{"id":"a","fields":[]}]""")]
    [InlineData("""[{"id":"a","fields":{},"minzoom":10,"maxzoom":1}]""")]
    public void RejectsVectorLayerSchemas(string schemas)
    {
        string json = "{\"tilejson\":\"3.0.0\",\"tiles\":[\"{z}/{x}/{y}\"],\"vector_layers\":" + schemas + "}";
        Assert.Throws<ArgumentException>(() => MapLibreTileJson.Parse(json, _document, _policy));
    }

    /// <summary>Malformed geographic coverage rejects before resource use.</summary>
    /// <param name="bounds">Invalid coordinates.</param>
    [Theory]
    [InlineData("[0,0,1]")]
    [InlineData("[0,0,0,10]")]
    [InlineData("[-181,0,10,10]")]
    [InlineData("[0,-91,10,10]")]
    [InlineData("[0,10,10,0]")]
    [InlineData("[0,0,181,10]")]
    [InlineData("[0,0,10,91]")]
    public void RejectsGeographicCoverage(string bounds)
    {
        string json = "{\"tilejson\":\"3.0.0\",\"tiles\":[\"{z}/{x}/{y}\"],\"bounds\":" + bounds + "}";
        Assert.Throws<ArgumentException>(() => MapLibreTileJson.Parse(json, _document, _policy));
    }
}
