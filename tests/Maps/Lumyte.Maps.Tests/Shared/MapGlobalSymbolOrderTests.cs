using Lumyte.Graphics.Text;
using Lumyte.Memory;
using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Source tile boundaries do not override explicitly configured symbol priority.</summary>
public sealed partial class MapVisualTests
{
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
