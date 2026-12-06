using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Strict camera source-edge and optional-member placement policies.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Camera optional flags admit missing members only at the enabled zoom state.</summary>
    /// <param name="iconMissing">Missing icon instead of missing text.</param>
    /// <param name="zoom">Boolean camera state.</param>
    /// <returns>Imported policy and actual fallback commands.</returns>
    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    public async Task CameraMissingPairMemberAsync(bool iconMissing, int zoom)
    {
        string image = iconMissing ? "[\"literal\",\"missing\"]" : "\"marker\"";
        string field = iconMissing ? "Cafe" : "Missing";
        string flag = iconMissing ? "icon-optional" : "text-optional";
        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":" + image + ",\"text-field\":\"" + field + "\",\"text-font\":[\"Test Font\"],\"" + flag + "\":[\"step\",[\"zoom\"],false,1,true]}}]}";
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, ["Test Font"]) };
        MapStyle imported = MapLibreStyle.Parse(json, "schema", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") }, texts);
        MapStyleLayer pass = imported.Layers[0];
        Assert.Equal(zoom == 1, iconMissing ? pass.ResolveIconOptional(zoom) : pass.ResolveTextOptional(zoom));
        var point = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
        var content = new MapTileContent([new("poi", 1024, [point])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync(imported.Layers.ToArray(), content: content);
        scene.Map.SetCamera(new(0, 0, zoom));
        Assert.Equal(zoom == 1 ? 2 : 1, Record(scene.Map).Count);
    }

    /// <summary>All strict camera flags reject malformed output even without matching source features.</summary>
    /// <param name="policy">Icon optional, text optional or source edge.</param>
    /// <param name="value">Invalid boolean result.</param>
    /// <returns>Whole-record zero-write validation.</returns>
    [Theory]
    [InlineData(0, "null")]
    [InlineData(0, "1")]
    [InlineData(0, "\"true\"")]
    [InlineData(1, "null")]
    [InlineData(1, "1")]
    [InlineData(1, "\"true\"")]
    [InlineData(2, "null")]
    [InlineData(2, "1")]
    [InlineData(2, "\"true\"")]
    public async Task InvalidCameraPairPolicyAsync(int policy, string value)
    {
        var label = new MapLabelStyle(new Dictionary<string, TextLayout2D>());
        var expression = MapStyleExpression.Parse("[\"literal\"," + value + "]");
        MapStyleLayer pass = policy == 2 ? MapStyleLayer.Labels("absent", label, new MapStyleRule().WithAvoidSymbolEdges(expression))
            : MapStyleLayer.PairedSymbols("absent", label, label).WithOptionalMembers(policy == 0 ? expression : null, policy == 1 ? expression : null);
        await using Scene scene = await Scene.CreateAsync([pass]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Camera optional policies retain all variable fitted retries before fallback and retain bounded candidate reservations.</summary>
    /// <param name="iconOptional">Choose text-only instead of icon-only fallback.</param>
    /// <param name="zoom">Camera flag state.</param>
    /// <returns>Fallback priority and zero-write budget checks.</returns>
    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    public async Task CameraFittedPairFallbackAsync(bool iconOptional, int zoom)
    {
        var catalog = new Dictionary<string, TextLayout2D> { ["marker"] = Layout("marker") };
        var icon = MapLabelStyle.Icons(catalog, MapStyleExpression.Parse("\"marker\""), avoidCollisions: iconOptional, collisionPadding: 0);
        MapLabelStyle text = MapLabelStyle.Icons(catalog, MapStyleExpression.Parse("\"marker\""), collisionPadding: 0)
            .WithVariableAnchors([new(0.5f, 0.5f), new(1, 0.5f)], [Vector2.Zero, new(-16, 0)]);
        var flag = MapStyleExpression.Parse("[\"step\",[\"zoom\"],false,1,true]");
        MapStyleLayer pair = MapStyleLayer.PairedSymbols("poi", icon, text).WithOptionalMembers(iconOptional ? flag : null, iconOptional ? null : flag)
            .WithIconTextFit(MapIconTextFit.Both, iconOptional ? new(32, 32, 32, 32) : new(2, 2, 2, 2));
        MapStyleLayer blocker = iconOptional ? MapStyleLayer.Symbols("poi", Layout("blocker"), scale: 0.1f) : MapStyleLayer.Symbols("poi", Layout("blocker"), offset: new(-12.5f, -5), scale: 4);
        var point = new MapTileFeature(1, MapGeometryType.Point, [new([new(512, 512)], false)], []);
        var content = new MapTileContent([new("poi", 1024, [point])], "v1", 65536, 65536);
        await using Scene scene = await Scene.CreateAsync([blocker, pair], content: content);
        scene.Map.SetCamera(new(0, 0, zoom));
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var commands = (IReadOnlyList<DrawingCommand2D>)property.GetValue(Record(scene.Map))!;
        Assert.Equal(zoom == 1 ? 2 : 1, commands.OfType<FillPathCommand2D>().Count());
        await using Scene budget = await Scene.CreateAsync([pair], new() { MaxLabels = 3, MaxLabelCandidates = 3 }, content: content);
        budget.Map.SetCamera(new(0, 0, zoom));
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => budget.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Clones reset strict flags without changing prototypes, filters, resources or existing fitting.</summary>
    [Fact]
    public void CameraPairPolicySnapshots()
    {
        var flag = MapStyleExpression.Parse("[\"step\",[\"zoom\"],false,1,true]");
        var feature = MapStyleExpression.Parse("[\"has\",\"flag\"]");
        var label = new MapLabelStyle(new Dictionary<string, TextLayout2D>());
        var original = MapStyleLayer.PairedSymbols("poi", label, label);
        MapStyleLayer changed = original.WithOptionalMembers(flag, flag);
        Assert.True(changed.ResolveIconOptional(1));
        Assert.True(changed.ResolveTextOptional(1));
        Assert.False(original.ResolveIconOptional(1));
        Assert.Null(changed.WithOptionalMembers(true, false).IconOptionalExpression);
        Assert.Throws<NotSupportedException>(() => original.WithOptionalMembers(feature, null));
        Assert.Throws<NotSupportedException>(() => MapStyleLayer.Labels("poi", label).WithOptionalMembers(flag));
        Assert.Throws<ArgumentOutOfRangeException>(() => changed.ResolveTextOptional(double.NaN));
        var rule = new MapStyleRule(sortKeyExpression: MapStyleExpression.Parse("1"));
        MapStyleRule edges = rule.WithAvoidSymbolEdges(flag);
        Assert.True(edges.ResolveAvoidSymbolEdges(1));
        Assert.False(rule.ResolveAvoidSymbolEdges(1));
        Assert.Null(edges.WithAvoidSymbolEdges(false).AvoidSymbolEdgesExpression);
        Assert.Same(rule.SortKeyExpression, edges.SortKeyExpression);
        Assert.Throws<NotSupportedException>(() => rule.WithAvoidSymbolEdges(feature));
        Assert.Throws<ArgumentOutOfRangeException>(() => edges.ResolveAvoidSymbolEdges(double.NaN));
    }
}
