using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Prepared dynamic text case selection outside recording and through imported rendering.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Attribute and camera transforms share exact catalog strings with the importer.</summary>
    /// <returns>Completed recording checks.</returns>
    [Fact]
    public async Task DynamicTextTransformPreparationAsync()
    {
        const string Layer = """
            {"id":"labels","type":"symbol","source":"osm","source-layer":"poi",
            "layout":{"text-font":["Test Font"],"text-field":"{name}","text-transform":["step",["zoom"],["get","case"],2,"uppercase"]}}
            """;
        var first = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], [new("name", "Main"), new("case", "lowercase")]);
        var second = new MapTileFeature(2, MapGeometryType.Point, [new([new(640, 640)], false)], [new("name", "Cafe"), new("case", "none")]);
        MapLibreTextCatalog catalog = MapLibreTextDemand.PrepareLayerCatalog(
            Layer,
            [first, second],
            [0, 2],
            ["Test Font"],
            (text, _, _, _, _) => Layout(text));
        var demand = MapLibreTextDemand.CollectLayer(Layer, [first, second], [0, 2], applyLayerEligibility: true);
        Assert.Equal(new[] { "CAFE", "Cafe", "MAIN", "main" }, demand.Texts);
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[" + Layer + "]}";
        MapStyle imported = MapLibreStyle.Parse(json, "schema", "v1", "osm", null, new Dictionary<string, MapLibreTextCatalog> { ["labels"] = catalog });
        var content = new MapTileContent([new("poi", 1024, [first, second])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray(), content: content);
        Assert.Equal(3, Record(scene.Map).Count);
        scene.Map.SetCamera(new(0, 0, 2));
        Assert.True(Record(scene.Map).Count > 1);
    }

    /// <summary>Invalid dynamic enum values fail before shaping; invisible branches remain lazy and work is bounded.</summary>
    [Fact]
    public void DynamicTextTransformAdmission()
    {
        const string Layer = """{"type":"symbol","layout":{"text-font":["Test Font"],"text-field":"{name}","text-transform":["get","case"]}}""";
        foreach (object value in new object[] { "invalid", 1, true })
        {
            var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("name", "Road"), new("case", value)]);
            int calls = 0;
            Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.PrepareLayerCatalog(
                Layer,
                [feature],
                [0],
                ["Test Font"],
                (text, _, _, _, _) =>
                {
                    calls++;
                    return Layout(text);
                }));
            Assert.Equal(0, calls);
            string hidden = Layer.Replace("\"text-field\"", "\"visibility\":\"none\",\"text-field\"", StringComparison.Ordinal);
            Assert.Empty(MapLibreTextDemand.CollectLayer(hidden, [feature], [0], applyLayerEligibility: true).Texts);
        }

        var valid = new MapTileFeature(1, MapGeometryType.Point, [], [new("name", "Road"), new("case", "uppercase")]);
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.CollectLayer(Layer, [valid], [0], maxNodeEvaluations: 1));
    }

    /// <summary>Preparation shares empty logical identities, nested none and strict lazy predicates with import.</summary>
    /// <param name="filter">Modern filter composition.</param>
    /// <param name="selected">Whether the feature should contribute demand.</param>
    [Theory]
    [InlineData("[\"all\"]", true)]
    [InlineData("[\"any\"]", false)]
    [InlineData("[\"none\"]", true)]
    [InlineData("[\"none\",false,[\"any\",false,false]]", true)]
    [InlineData("[\"none\",true,[\"get\",\"missing\"]]", false)]
    [InlineData("[\"all\",false,[\"get\",\"missing\"]]", false)]
    [InlineData("[\"any\",true,[\"get\",\"missing\"]]", true)]
    public void EligibleLogicalTextDemand(string filter, bool selected)
    {
        string layer = "{\"type\":\"symbol\",\"filter\":" + filter + ",\"layout\":{\"text-field\":\"Road\"}}";
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], []);
        var demand = MapLibreTextDemand.CollectLayer(layer, [feature], [0], applyLayerEligibility: true);
        Assert.Equal(selected ? 1 : 0, demand.Texts.Count);
    }

    /// <summary>Evaluated nonboolean predicates fail before callbacks; hidden invalid branches remain lazy.</summary>
    [Fact]
    public void EligibleLogicalTextAdmission()
    {
        const string Layer = """{"type":"symbol","filter":["none",["get","invalid"]],"layout":{"text-field":"Road"}}""";
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("invalid", 1)]);
        int callbacks = 0;
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.PrepareLayerCatalog(
            Layer,
            [feature],
            [0],
            ["Font"],
            (text, _, _, _, _) =>
            {
                callbacks++;
                return Layout(text);
            },
            applyLayerEligibility: true));
        Assert.Equal(0, callbacks);
        string hidden = Layer.Replace("\"text-field\"", "\"visibility\":\"none\",\"text-field\"", StringComparison.Ordinal);
        Assert.Empty(MapLibreTextDemand.CollectLayer(hidden, [feature], [0], applyLayerEligibility: true).Texts);
    }

    /// <summary>Admission limits apply before shaping even for hidden or short-circuited filters.</summary>
    [Fact]
    public void EligibleLogicalTextResourceLimits()
    {
        string wide = "[\"all\"," + string.Join(",", Enumerable.Repeat("true", 1024)) + "]";
        string deep = "true";
        for (int depth = 0; depth < 33; depth++)
        {
            deep = "[\"none\"," + deep + "]";
        }

        foreach (string filter in new[] { wide, deep, "[\"any\",true,[\"==\",\"kind\",\"road\"]]" })
        {
            string layer = "{\"type\":\"symbol\",\"filter\":" + filter + ",\"layout\":{\"visibility\":\"none\",\"text-field\":\"Road\"}}";
            int callbacks = 0;
            Assert.ThrowsAny<Exception>(() => MapLibreTextDemand.PrepareLayerCatalog(
                layer,
                [],
                [0],
                ["Font"],
                (text, _, _, _, _) =>
                {
                    callbacks++;
                    return Layout(text);
                },
                applyLayerEligibility: true));
            Assert.Equal(0, callbacks);
        }
    }

    /// <summary>Repeated lazy predicates consume the aggregate execution budget before any shaping callback.</summary>
    [Fact]
    public void EligibleLogicalTextExecutionLimits()
    {
        string filter = "[\"all\"," + string.Join(",", Enumerable.Repeat("[\"==\",[\"get\",\"kind\"],\"road\"]", 20)) + "]";
        string layer = "{\"type\":\"symbol\",\"filter\":" + filter + ",\"layout\":{\"text-field\":\"Road\"}}";
        var feature = new MapTileFeature(1, MapGeometryType.Point, [], [new("kind", "road")]);
        Assert.Equal("Road", Assert.Single(MapLibreTextDemand.CollectLayer(layer, [feature], [0], applyLayerEligibility: true).Texts));
        int callbacks = 0;
        Assert.Throws<InvalidOperationException>(() => MapLibreTextDemand.PrepareLayerCatalog(
            layer,
            [feature],
            [0, 1],
            ["Font"],
            (text, _, _, _, _) =>
            {
                callbacks++;
                return Layout(text);
            },
            maxNodeEvaluations: 40,
            applyLayerEligibility: true));
        Assert.Equal(0, callbacks);
    }
}
