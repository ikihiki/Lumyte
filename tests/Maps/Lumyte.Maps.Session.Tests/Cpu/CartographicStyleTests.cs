using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Bounded cartographic paint selection, line work, symbols and text placement.</summary>
public sealed partial class CartographicStyleTests
{
    /// <summary>Attribute conditions keep scalar types and half-open continuous zoom ranges.</summary>
    /// <returns>The recording assertions.</returns>
    [Fact]
    public async Task AttributeAndZoomSelectionAsync()
    {
        MapTileAttribute[] attributes = [new("class", "primary"), new("layer", 1L)];
        var rule = new MapStyleRule(attributes, minZoom: 1, maxZoom: 2);
        attributes[0] = new("class", "changed");
        await using Scene scene = await Scene.CreateAsync([new("roads", new(1, 0, 0, 1), new StrokeStyle2D(), rule: rule)]);
        Assert.Equal(1, Record(scene.Map).Count);
        scene.Map.SetCamera(new(0, 0, 1));
        Assert.Equal(2, Record(scene.Map).Count);
        scene.Map.SetCamera(new(0, 0, 2));
        Assert.Equal(1, Record(scene.Map).Count);
        await using Scene wrongType = await Scene.CreateAsync([new("roads", new(1, 0, 0, 1), new StrokeStyle2D(), rule: new MapStyleRule([new("layer", 1UL)]))]);
        Assert.Equal(1, Record(wrongType.Map).Count);
    }

    /// <summary>Polygon outlines are explicit, leaving the old line-only stroke contract unchanged.</summary>
    /// <returns>The fill and stroke recording assertions.</returns>
    [Fact]
    public async Task LandUseAndPolygonOutlinesAsync()
    {
        await using Scene scene = await Scene.CreateAsync([
            new("parks", new(0, 1, 0, 1)),
            new("parks", new(0, 0, 0, 1), new StrokeStyle2D(), rule: new MapStyleRule(geometryType: MapGeometryType.Polygon)),
        ]);
        Assert.Equal(3, Record(scene.Map).Count);
        await using Scene legacy = await Scene.CreateAsync([new("parks", new(0, 0, 0, 1), new StrokeStyle2D())]);
        Assert.Equal(1, Record(legacy.Map).Count);
    }

    /// <summary>Dash patterns split strokes, preserve phase and reject excessive expansion before touching canvas.</summary>
    /// <returns>The fragmentation and preflight assertions.</returns>
    [Fact]
    public async Task DashesAndBoundedExpansionAsync()
    {
        await using Scene scene = await Scene.CreateAsync([new("roads", new(1, 1, 1, 1), new StrokeStyle2D(), dash: new MapDashStyle([8, 4], -3))]);
        Assert.InRange(Record(scene.Map).Count, 10, 100);
        await using Scene excessive = await Scene.CreateAsync([new("roads", new(1, 1, 1, 1), new StrokeStyle2D(), dash: new MapDashStyle([float.Epsilon, float.Epsilon]))]);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => excessive.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Halos are drawn before fills and shared collision state gives earlier passes priority.</summary>
    /// <returns>The halo and collision assertions.</returns>
    [Fact]
    public async Task HalosAndGlobalCollisionPriorityAsync()
    {
        var labels = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, avoidCollisions: true, haloWidth: 3);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("poi", labels), MapStyleLayer.Labels("poi", labels)]);
        Assert.Equal(3, Record(scene.Map).Count);
        var overlapping = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") }, haloWidth: 3);
        await using Scene all = await Scene.CreateAsync([MapStyleLayer.Labels("poi", overlapping)]);
        Assert.Equal(5, Record(all.Map).Count);
    }

    /// <summary>Candidate limits reject before recording; accepted-label caps stop deterministically.</summary>
    /// <returns>The bounded label assertions.</returns>
    [Fact]
    public async Task LabelCandidateAndAcceptedCapsAsync()
    {
        var labels = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Cafe"] = Layout("Cafe") });
        await using Scene excessive = await Scene.CreateAsync([MapStyleLayer.Labels("poi", labels)], new() { MaxLabelCandidates = 1, MaxLabels = 1 });
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => excessive.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        await using Scene capped = await Scene.CreateAsync([MapStyleLayer.Labels("poi", labels)], new() { MaxLabels = 1 });
        Assert.Equal(2, Record(capped.Map).Count);
    }

    /// <summary>Lines and polygon interiors can select labels without inventing point features.</summary>
    /// <returns>The horizontal placement assertions.</returns>
    [Fact]
    public async Task LineAndPolygonPlacementAsync()
    {
        var line = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main") }, placement: MapLabelPlacement.LineCenter);
        var polygon = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Park"] = Layout("Park") }, placement: MapLabelPlacement.PolygonInterior);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("roads", line), MapStyleLayer.Labels("parks", polygon)]);
        Assert.Equal(3, Record(scene.Map).Count);
    }

    /// <summary>Single-line outline glyphs can follow source lines.</summary>
    /// <returns>The glyph placement assertions.</returns>
    [Fact]
    public async Task AlongLineAndVectorSymbolsAsync()
    {
        var line = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main", 2) }, placement: MapLabelPlacement.AlongLine, haloWidth: 2);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("roads", line), MapStyleLayer.Symbols("poi", Layout("symbol"))]);
        Assert.Equal(7, Record(scene.Map).Count);
    }

    /// <summary>Exclusions keep tunnel/bridge passes separate and missing tags remain surface candidates.</summary>
    /// <returns>The exclusion assertions.</returns>
    [Fact]
    public async Task ExcludedAttributesAndIndependentPresetAsync()
    {
        await using Scene rejected = await Scene.CreateAsync([new("roads", new(1, 1, 1, 1), new StrokeStyle2D(), rule: new MapStyleRule(excludedAttributes: [new("layer", 1L)]))]);
        Assert.Equal(1, Record(rejected.Map).Count);
        await using Scene missing = await Scene.CreateAsync([new("roads", new(1, 1, 1, 1), new StrokeStyle2D(), rule: new MapStyleRule(excludedAttributes: [new("tunnel", "yes")]))]);
        Assert.Equal(2, Record(missing.Map).Count);
        MapStyle preset = MapCartographicStyle.Create("cartographic", "v1");
        Assert.Contains(preset.Layers, layer => layer.SourceLayer == "railways" && layer.Dash is not null);
        Assert.Contains(preset.Layers, layer => layer.SourceLayer == "parks");
        Assert.Contains(preset.Layers, layer => layer.Rule?.Attributes.Any(attribute => attribute.Name == "bridge") == true);
    }

    /// <summary>Line repetition uses logical pixels and shares candidate limits.</summary>
    /// <returns>The repeated placement and admission assertions.</returns>
    [Fact]
    public async Task RepeatedRoadLabelsAsync()
    {
        var labels = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main") }, placement: MapLabelPlacement.LineCenter, repeatDistance: 64);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("roads", labels)]);
        Assert.Equal(5, Record(scene.Map).Count);
        await using Scene excessive = await Scene.CreateAsync([MapStyleLayer.Labels("roads", labels)], new() { MaxLabelCandidates = 3, MaxLabels = 3 });
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => excessive.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapLabelStyle(new Dictionary<string, TextLayout2D>(), repeatDistance: 10));
    }

    /// <summary>Reversed and vertical lines remain readable; excessive glyph bends reject the entire label.</summary>
    /// <param name="lineCase">The line orientation or bend fixture.</param>
    /// <param name="commands">Expected command count including the background.</param>
    /// <returns>The whole-label placement assertions.</returns>
    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 3)]
    [InlineData(3, 1)]
    public async Task LineDirectionAndBendLimitsAsync(int lineCase, int commands)
    {
        var labels = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main", 2) }, placement: MapLabelPlacement.AlongLine);
        await using Scene scene = await Scene.CreateAsync([MapStyleLayer.Labels("roads", labels)], lineCase: lineCase);
        Assert.Equal(commands, Record(scene.Map).Count);
    }

    /// <summary>Public style inputs fail early rather than creating unbounded conversion loops.</summary>
    [Fact]
    public void RejectsInvalidStyleInputs()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapDashStyle([0, 1]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapDashStyle([1, 2, 3]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapDashStyle([1, float.NaN]));
        Assert.Throws<ArgumentException>(() => new MapStyleLayer("roads", new(1, 1, 1, 1), dash: new MapDashStyle([1, 1])));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapStyleRule(minZoom: 2, maxZoom: 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapStyleRule(maxZoom: double.NaN));
        Assert.Throws<ArgumentException>(() => new MapStyleRule([new("value", 1)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapLabelStyle(new Dictionary<string, TextLayout2D>(), haloWidth: float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MapLabelStyle(new Dictionary<string, TextLayout2D>(), placement: (MapLabelPlacement)99));
    }
}
