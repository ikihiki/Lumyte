using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Painter sorting is independent from collision placement and uses original symbol anchors.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Auto/key/source/viewport precedence and ignore-placement select the expected last-painted symbol.</summary>
    /// <param name="mode">Literal painter policy, or omitted spec default.</param>
    /// <param name="keyed">Configure a key that opposes viewport order.</param>
    /// <param name="overlap">Allow both symbols directly.</param>
    /// <param name="ignore">Permit later symbols to overlap by ignoring placement.</param>
    /// <param name="redLast">Expected final foreground.</param>
    /// <returns>Actual recorded painter order.</returns>
    [Theory]
    [InlineData(null, false, true, false, true)]
    [InlineData("auto", false, true, false, true)]
    [InlineData("auto", true, true, false, false)]
    [InlineData("source", false, true, false, false)]
    [InlineData("source", true, true, false, false)]
    [InlineData("viewport-y", false, true, false, true)]
    [InlineData("viewport-y", true, true, false, true)]
    [InlineData("viewport-y", false, false, true, true)]
    [InlineData("source", false, false, true, false)]
    public async Task SymbolZOrderPrecedenceAsync(string? mode, bool keyed, bool overlap, bool ignore, bool redLast)
    {
        string? ordering = mode is null ? null : "\"" + mode + "\"";
        await using SymbolOrderScene scene = await SymbolOrderScene.CreateAsync(overlap, false, false, ordering: ordering, viewportCase: true, keyed: keyed, ignore: ignore);
        FillPathCommand2D[] fills = SymbolOrderFills(scene.Map);
        Assert.Equal(2, fills.Length);
        Assert.Equal(redLast ? 1 : 0, Assert.IsType<SolidPaintNode2D>(fills[^1].Paint.Root).Color.R);
        FillPathCommand2D[] repeated = SymbolOrderFills(scene.Map);
        Assert.Equal(fills.Length, repeated.Length);
        Assert.Equal(redLast ? 1 : 0, Assert.IsType<SolidPaintNode2D>(repeated[^1].Paint.Root).Color.R);
    }

    /// <summary>Camera enum selection changes painter order while literal reset and feature dependencies remain strict.</summary>
    /// <returns>Camera ordering and immutable policy checks.</returns>
    [Fact]
    public async Task CameraSymbolZOrderAsync()
    {
        await using SymbolOrderScene scene = await SymbolOrderScene.CreateAsync(true, false, false, ordering: "[\"step\",[\"zoom\"],\"source\",2,\"viewport-y\"]", viewportCase: true, keyed: false);
        Assert.Equal(0, Assert.IsType<SolidPaintNode2D>(SymbolOrderFills(scene.Map)[^1].Paint.Root).Color.R);
        scene.Map.SetCamera(new(0, 0, 2));
        Assert.Equal(1, Assert.IsType<SolidPaintNode2D>(SymbolOrderFills(scene.Map)[^1].Paint.Root).Color.R);
        var labels = MapLabelStyle.Icons(new Dictionary<string, TextLayout2D> { ["m"] = RectangleLayout("m", 1) }, MapStyleExpression.Parse("\"m\""));
        var source = MapStyleLayer.Labels("poi", labels);
        MapStyleLayer changed = source.WithSymbolZOrder(MapStyleExpression.Parse("\"viewport-y\""));
        Assert.Equal(MapSymbolZOrder.Source, source.ResolveSymbolZOrder(1));
        Assert.Equal(MapSymbolZOrder.ViewportY, changed.ResolveSymbolZOrder(1));
        Assert.Null(changed.WithSymbolZOrder(MapSymbolZOrder.Auto).SymbolZOrderExpression);
        Assert.Throws<NotSupportedException>(() => source.WithSymbolZOrder(MapStyleExpression.Parse("[\"get\",\"mode\"]")));
        Assert.Throws<ArgumentException>(() => source.WithSymbolZOrder((MapSymbolZOrder)99));
        Assert.Throws<ArgumentException>(() => new MapStyleLayer("poi", new(1, 0, 0, 1)).WithSymbolZOrder(MapSymbolZOrder.Auto));
        Assert.Throws<ArgumentOutOfRangeException>(() => changed.ResolveSymbolZOrder(double.NaN));
    }

    /// <summary>Invalid camera enum results reject before any painter queue or canvas writes.</summary>
    /// <param name="value">Malformed camera enum result.</param>
    /// <returns>Strict whole-record failure.</returns>
    [Theory]
    [InlineData("null")]
    [InlineData("1")]
    [InlineData("\"invalid\"")]
    public async Task InvalidSymbolZOrderAsync(string value)
    {
        await using SymbolOrderScene scene = await SymbolOrderScene.CreateAsync(true, false, false, ordering: "[\"literal\"," + value + "]", viewportCase: true, keyed: false);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Viewport-y and source order diverge in actual overlapping pixels and survive retained replay.</summary>
    /// <returns>Thirty-six native readbacks across explicit enum policies and sort-key precedence.</returns>
    [Trait("Execution", "Gpu")]
    [MapGpuFact]
    public async Task SymbolZOrderPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        foreach (string mode in new[] { "source", "viewport-y", "auto" })
        {
            foreach (bool keyed in new[] { false, true })
            {
                await using SymbolOrderScene scene = await SymbolOrderScene.CreateAsync(true, false, false, ordering: "\"" + mode + "\"", viewportCase: true, keyed: keyed);
                var canvas = new Canvas2D();
                canvas.Begin();
                scene.Map.Record(canvas);
                DrawList2D recording = canvas.End();
                bool red = mode == "viewport-y" || (mode == "auto" && !keyed);
                foreach (float dpi in new[] { 1f, 1.5f, 2f })
                {
                    var replay = new Canvas2D();
                    replay.Begin();
                    replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                    replay.Replay(recording);
                    byte[] pixels = await RenderAsync(device, replay.End(), null, dpi);
                    Pixel(pixels, dpi, 256, 60, (byte)(red ? 255 : 0), 0, (byte)(red ? 0 : 255));
                    using var retained = new DrawingScene2D();
                    DrawingNodeId2D node = retained.Insert(retained.Root, 0, recording);
                    retained.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                    using DrawingSceneReadLease2D borrow = retained.Borrow();
                    Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi));
                }
            }
        }
    }

    /// <summary>Typed numeric attributes and feature IDs are numeric keys without string or boolean coercion.</summary>
    /// <param name="kind">Scalar representation.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    public void TypedSymbolSortKeys(int kind)
    {
        object value = kind switch
        {
            0 => 7d,
            1 => 7f,
            2 => 7L,
            3 => 7UL,
            4 => 7,
            5 => 7m,
            6 => "7",
            7 => true,
            8 => double.NaN,
            _ => float.PositiveInfinity,
        };
        var feature = new MapTileFeature(7, MapGeometryType.Point, [], [new("sort", value)]);
        var rule = new MapStyleRule(sortKeyExpression: MapStyleExpression.Parse("[\"get\",\"sort\"]"));
        if (kind < 6)
        {
            Assert.Equal(7, rule.ResolveSortKey(feature, 1));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => rule.ResolveSortKey(feature, 1));
        }

        Assert.Equal(7, new MapStyleRule(sortKeyExpression: MapStyleExpression.Parse("[\"id\"]")).ResolveSortKey(feature, 1));
    }

    private static FillPathCommand2D[] SymbolOrderFills(MapSession map)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        map.Record(canvas);
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        return ((IReadOnlyList<DrawingCommand2D>)property.GetValue(canvas.End())!).OfType<FillPathCommand2D>().ToArray();
    }
}
