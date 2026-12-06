using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Source tile boundaries do not override explicitly configured symbol priority.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Global key ordering selects collisions and painter order; ties retain normalized tile traversal.</summary>
    /// <param name="overlap">Allow both labels.</param>
    /// <param name="reverse">Reverse source traversal.</param>
    /// <param name="tie">Give both symbols the same key.</param>
    /// <returns>Recorded independent feature colors in global priority order.</returns>
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    public async Task GlobalSymbolSortPriorityAsync(bool overlap, bool reverse, bool tie)
    {
        await using SymbolOrderScene scene = await SymbolOrderScene.CreateAsync(overlap, reverse, tie);
        var canvas = new Canvas2D();
        canvas.Begin();
        scene.Map.Record(canvas);
        DrawList2D recording = canvas.End();
        System.Reflection.PropertyInfo property = typeof(DrawList2D).GetProperty("Commands", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        FillPathCommand2D[] fills = ((IReadOnlyList<DrawingCommand2D>)property.GetValue(recording)!).OfType<FillPathCommand2D>().ToArray();
        Assert.Equal(overlap ? 2 : 1, fills.Length);
        bool firstRed = tie && !reverse;
        Assert.Equal(firstRed ? 1 : 0, Assert.IsType<SolidPaintNode2D>(fills[0].Paint.Root).Color.R);
        if (overlap)
        {
            Assert.Equal(firstRed ? 0 : 1, Assert.IsType<SolidPaintNode2D>(fills[^1].Paint.Root).Color.R);
        }
    }

    /// <summary>Aggregate feature-copy scratch caps and malformed keys fail before any canvas writes.</summary>
    /// <param name="caseId">Global entry cap, CPU budget, or a malformed key in the second source.</param>
    /// <returns>Atomic preflight rejection.</returns>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task GlobalSymbolSortPreflightAsync(int caseId)
    {
        await using SymbolOrderScene scene = await SymbolOrderScene.CreateAsync(true, false, false, caseId == 0 ? 32769 : 1, caseId == 1 ? new() { MaxRecordingCpuBytes = 1024 } : null, caseId == 2);
        var canvas = new Canvas2D();
        canvas.Begin();
        Assert.Throws<InvalidOperationException>(() => scene.Map.Record(canvas));
        Assert.Equal(0, canvas.End().Count);
    }

    /// <summary>Adjacent source anchors overlap on actual GPU pixels independent of source traversal.</summary>
    /// <returns>Twenty-four software/hardware Vulkan readbacks with immediate/retained equivalence.</returns>
    [Trait("Execution", "Gpu")]
    [MapGpuFact]
    public async Task GlobalSymbolSortPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        foreach (bool overlap in new[] { false, true })
        {
            foreach (bool reverse in new[] { false, true })
            {
                await using SymbolOrderScene scene = await SymbolOrderScene.CreateAsync(overlap, reverse, false);
                var canvas = new Canvas2D();
                canvas.Begin();
                scene.Map.Record(canvas);
                DrawList2D recording = canvas.End();
                foreach (float dpi in new[] { 1f, 1.5f, 2f })
                {
                    var replay = new Canvas2D();
                    replay.Begin();
                    replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                    replay.Replay(recording);
                    byte[] pixels = await RenderAsync(device, replay.End(), null, dpi);
                    Pixel(pixels, dpi, 256, 63, (byte)(overlap ? 255 : 0), 0, (byte)(overlap ? 0 : 255));
                    Pixel(pixels, dpi, 220, 10, 0, 0, 0);
                    using var retained = new DrawingScene2D();
                    DrawingNodeId2D node = retained.Insert(retained.Root, 0, recording);
                    retained.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                    using DrawingSceneReadLease2D borrow = retained.Borrow();
                    Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi));
                }
            }
        }
    }

    private sealed class SymbolOrderScene : IAsyncDisposable
    {
        private readonly MemoryManager _memory = new();
        private readonly ResourceManager _manager;

        private SymbolOrderScene(bool overlap, bool reverse, bool tie, int count, MapSessionOptions? options, bool invalid, string? ordering, bool viewportCase, bool keyed, bool ignore)
        {
            _manager = new ResourceManager("symbol-order", new Source(), [new SymbolOrderStage(count, reverse, viewportCase)], _memory, new Runtime());
            string key = tie ? "1" : invalid ? "[\"case\",[\"==\",[\"id\"],1],2,null]" : "[\"case\",[\"==\",[\"id\"],1],2,1]";
            string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"marker\",\"icon-allow-overlap\":" + (overlap ? "true" : "false") + ",\"symbol-sort-key\":" + key + "},\"paint\":{\"icon-color\":[\"match\",[\"id\"],1,\"red\",\"blue\"]}}]}";
            if (viewportCase)
            {
                System.Text.Json.Nodes.JsonNode root = System.Text.Json.Nodes.JsonNode.Parse(json)!;
                System.Text.Json.Nodes.JsonNode layout = root["layers"]![0]!["layout"]!;
                if (keyed)
                {
                    layout["symbol-sort-key"] = System.Text.Json.Nodes.JsonNode.Parse("[\"id\"]");
                }
                else
                {
                    layout.AsObject().Remove("symbol-sort-key");
                }

                if (ordering is not null)
                {
                    layout["symbol-z-order"] = System.Text.Json.Nodes.JsonNode.Parse(ordering);
                }

                layout["icon-ignore-placement"] = ignore;
                json = root.ToJsonString();
            }

            MapStyle imported = MapLibreStyle.Parse(json, "symbol-order", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = RectangleLayout("marker", 1) });
            MapTileId[] ids = reverse ? [new(1, 1, 0), new(1, 0, 0)] : [new(1, 0, 0), new(1, 1, 0)];
            Map = new(_manager, new SymbolOrderTiles(), new("symbol-order", "v1", new(0, 0, 0, 1), imported.Layers), options ?? new(), ids);
            Map.SetViewport(new(512, 128));
            Map.SetCamera(new(0, 0, 1));
        }

        internal MapSession Map { get; }

        public async ValueTask DisposeAsync()
        {
            await Map.DisposeAsync();
            await _manager.DisposeAsync();
            await _memory.DisposeAsync();
        }

        internal static async Task<SymbolOrderScene> CreateAsync(bool overlap, bool reverse, bool tie, int count = 1, MapSessionOptions? options = null, bool invalid = false, string? ordering = null, bool viewportCase = false, bool keyed = true, bool ignore = false)
        {
            var scene = new SymbolOrderScene(overlap, reverse, tie, count, options, invalid, ordering, viewportCase, keyed, ignore);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (scene.Map.PublishedTiles != 2)
            {
                scene.Map.Advance();
                await Task.Delay(1, deadline.Token);
            }

            return scene;
        }
    }

    private sealed class SymbolOrderTiles() : MapTileSet("symbol-order", "v1", "symbol-order", 1, 2, "handmade global symbol priority", new("symbol-order"))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new($"symbol-order/{id.X}");
    }

    private sealed class SymbolOrderStage(int count, bool reverse, bool viewportCase) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            bool left = context.Address.Id.Value!.EndsWith('0');
            var point = new MapTileFeature(left != reverse ? 1UL : 2UL, MapGeometryType.Point, count == 1 ? [new([new(left ? 1023 : 0, viewportCase ? left ? 1020 : 1012 : 1023)], false)] : [], []);
            MapTileFeature[] features = Enumerable.Repeat(point, count).ToArray();
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, [.. features])], "v1", 8 * 1024 * 1024, 8 * 1024 * 1024));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
