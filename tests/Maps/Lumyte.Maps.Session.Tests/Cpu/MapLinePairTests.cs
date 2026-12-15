using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Line icon/text candidates share source anchors but retain independent orientation, collision and optional policies.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Missing line members respect camera optional flags without publishing a required half-pair.</summary>
    /// <param name="iconMissing">Omit icon rather than text.</param>
    /// <param name="zoom">Optional camera state.</param>
    /// <returns>Actual component command counts.</returns>
    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    public async Task MissingLinePairMemberAsync(bool iconMissing, int zoom)
    {
        string extra = (iconMissing ? "\"icon-optional\"" : "\"text-optional\"") + ":[\"step\",[\"zoom\"],false,1,true]";
        MapStyle style = LinePairStyle(extra, iconMissing, !iconMissing);
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: LinePairContent());
        scene.Map.SetCamera(new(0, 0, zoom));
        Assert.Equal(zoom == 0 ? 0 : iconMissing ? 2 : 1, LineOrientationFills(scene.Map).Length);
    }

    /// <summary>Icon and text independently normalize a reversed line while remaining on one canonical source anchor.</summary>
    /// <param name="reverse">Reverse the path.</param>
    /// <returns>Three component geometries with independent upright transforms.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task IndependentLinePairOrientationAsync(bool reverse)
    {
        MapStyle style = LinePairStyle("\"icon-rotation-alignment\":\"map\",\"text-rotation-alignment\":\"map\"");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: LinePairContent(vertical: true, reverse: reverse));
        FillPathCommand2D[] fills = LineOrientationFills(scene.Map);
        Assert.Equal(3, fills.Length);
        Assert.InRange(fills[0].State.Transform.M12, (reverse ? -1 : 1) - 0.0001f, (reverse ? -1 : 1) + 0.0001f);
        Assert.InRange(fills[1].State.Transform.M12, 0.9999f, 1.0001f);
        Assert.InRange(fills[2].State.Transform.M12, 0.9999f, 1.0001f);
    }

    /// <summary>Translated member boxes collide independently; optional fallback never drops the required member.</summary>
    /// <param name="iconBlocked">Block icon instead of text.</param>
    /// <param name="optional">Permit the blocked member to be omitted.</param>
    /// <returns>Blocker plus the expected surviving components.</returns>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task BlockedLinePairMemberAsync(bool iconBlocked, bool optional)
    {
        string extra = (iconBlocked ? "\"icon-optional\"" : "\"text-optional\"") + ":" + (optional ? "true" : "false");
        MapStyle style = LinePairStyle(extra, paint: "\"icon-translate\":[-24,0],\"text-translate\":[24,0]");
        var blocker = MapStyleLayer.Symbols("blocker", Layout("b"), offset: new(-12, -5), scale: 0.2f);
        MapTileContent roads = LinePairContent();
        var feature = new MapTileFeature(2, MapGeometryType.Point, [new([new(iconBlocked ? 464 : 560, 512)], false)], []);
        var content = new MapTileContent([.. roads.Layers, new("blocker", 1024, [feature])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync([blocker, .. style.Layers], content: content);
        Assert.Equal(optional ? iconBlocked ? 3 : 2 : 1, LineOrientationFills(scene.Map).Length);
    }

    /// <summary>One accepted-label slot only admits a half-pair when its missing companion is optional.</summary>
    /// <param name="iconOptional">Allow text-only fallback.</param>
    /// <param name="textOptional">Allow icon-only fallback.</param>
    /// <param name="fills">Expected geometry count.</param>
    /// <returns>Capacity-safe optional acceptance.</returns>
    [Theory]
    [InlineData(false, false, 0)]
    [InlineData(true, false, 2)]
    [InlineData(false, true, 1)]
    [InlineData(true, true, 2)]
    public async Task LinePairAcceptedCapacityAsync(bool iconOptional, bool textOptional, int fills)
    {
        MapStyle style = LinePairStyle("\"icon-text-fit\":\"none\",\"icon-optional\":" + (iconOptional ? "true" : "false") + ",\"text-optional\":" + (textOptional ? "true" : "false"));
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), new() { MaxLabels = 1 }, content: LinePairContent());
        Assert.Equal(fills, LineOrientationFills(scene.Map).Length);
    }

    /// <summary>Repeated pairs reserve both members and reject mismatched independent API spacing before writes.</summary>
    /// <returns>Full repeat group and atomic candidate/spacing guards.</returns>
    [Fact]
    public async Task RepeatedLinePairBudgetsAsync()
    {
        MapStyle style = LinePairStyle("\"symbol-placement\":\"line\",\"symbol-spacing\":64,\"icon-allow-overlap\":true,\"text-allow-overlap\":true");
        await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: LinePairContent());
        scene.Map.SetViewport(new(512, 512));
        Assert.Equal(12, LineOrientationFills(scene.Map).Length);
        await using Scene budget = await Scene.CreateAsync(style.Layers.ToArray(), new() { MaxLabels = 7, MaxLabelCandidates = 7 }, content: LinePairContent());
        budget.Map.SetViewport(new(512, 512));
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => budget.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        var catalog = new Dictionary<string, TextLayout2D> { ["m"] = Layout("m") };
        MapLabelStyle icon = MapLabelStyle.Icons(catalog, MapStyleExpression.Parse("\"m\"")).WithRigidLinePlacement(64);
        var text = MapLabelStyle.Icons(catalog, MapStyleExpression.Parse("\"m\""), placement: MapLabelPlacement.AlongLine, repeatDistance: 128);
        await using Scene mismatch = await Scene.CreateAsync([MapStyleLayer.PairedSymbols("roads", icon, text)], content: new([], "v1", 65536, 65536));
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => mismatch.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Singleton rigid and viewport line components apply screen translation exactly once.</summary>
    /// <param name="icon">Select rigid icon instead of viewport text.</param>
    /// <returns>Difference from unshifted recording equals declared logical translation.</returns>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SingletonLineTranslationOnceAsync(bool icon)
    {
        string layout = icon ? "\"icon-image\":\"marker\"" : "\"text-field\":\"AB\",\"text-font\":[\"Test Font\"],\"text-rotation-alignment\":\"viewport\"";
        string prefix = icon ? "icon" : "text";
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["pair"] = new(new Dictionary<string, TextLayout2D> { ["AB"] = Layout("AB", 2) }, ["Test Font"]) };
        Vector2? baseline = null;
        foreach (bool shifted in new[] { false, true })
        {
            string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"pair\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":{\"symbol-placement\":\"line-center\"," + layout + "},\"paint\":{\"" + prefix + "-translate\":[" + (shifted ? "12,-7" : "0,0") + "]}}]}";
            MapStyle style = MapLibreStyle.Parse(json, "cartographic", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, texts);
            await using Scene scene = await Scene.CreateAsync(style.Layers.ToArray(), content: LinePairContent());
            Vector2 position = LineOrientationFills(scene.Map)[0].State.Transform.Translation;
            if (baseline is { } origin)
            {
                Assert.Equal(new Vector2(12, -7), position - origin);
            }
            else
            {
                baseline = position;
            }
        }
    }

    /// <summary>Visible line fitting remains explicit rejection rather than silent omission.</summary>
    /// <param name="setting">Unsupported fit mode or padding.</param>
    [Theory]
    [InlineData("\"icon-text-fit\":\"both\"")]
    [InlineData("\"icon-text-fit\":[\"literal\",\"none\"]")]
    [InlineData("\"icon-text-fit-padding\":[1,0,0,0]")]
    public void UnsupportedLinePairFitting(string setting)
        => Assert.Throws<NotSupportedException>(() => LinePairStyle(setting));

    private static MapStyle LinePairStyle(string extra, bool iconMissing = false, bool textMissing = false, string paint = "")
    {
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"pair\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":{\"symbol-placement\":\"line-center\",\"icon-image\":" + (iconMissing ? "[\"literal\",\"missing\"]" : "\"marker\"") + ",\"text-field\":\"" + (textMissing ? "Missing" : "AB") + "\",\"text-font\":[\"Test Font\"],\"icon-rotation-alignment\":\"viewport\",\"text-rotation-alignment\":\"viewport\"" + "},\"paint\":{\"icon-color\":\"red\",\"text-color\":\"green\"" + "}}]}";
        System.Text.Json.Nodes.JsonNode root = System.Text.Json.Nodes.JsonNode.Parse(json)!;
        foreach ((string Kind, string Patch) patch in new[] { ("layout", extra), ("paint", paint) })
        {
            using var document = System.Text.Json.JsonDocument.Parse("{" + patch.Patch + "}");
            foreach (System.Text.Json.JsonProperty property in document.RootElement.EnumerateObject())
            {
                root["layers"]![0]![patch.Kind]![property.Name] = System.Text.Json.Nodes.JsonNode.Parse(property.Value.GetRawText());
            }
        }

        json = root.ToJsonString();
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["pair"] = new(new Dictionary<string, TextLayout2D> { ["AB"] = Layout("AB", 2) }, ["Test Font"]) };
        return MapLibreStyle.Parse(json, "cartographic", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, texts);
    }

    private static MapTileContent LinePairContent(bool vertical = false, bool reverse = false)
    {
        MapPoint[] points = vertical ? [new(512, 256), new(512, 768)] : [new(256, 512), new(768, 512)];
        if (reverse)
        {
            Array.Reverse(points);
        }

        var feature = new MapTileFeature(1, MapGeometryType.LineString, [new([.. points], false)], []);
        return new([new("roads", 1024, [feature])], "v1", 65536, 65536);
    }
}
