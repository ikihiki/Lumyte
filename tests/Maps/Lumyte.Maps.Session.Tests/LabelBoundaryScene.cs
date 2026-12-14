using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Memory;
using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>A real resource session containing an attributed test point and prepared rectangle glyph.</summary>
internal sealed class LabelBoundaryScene : IAsyncDisposable
{
    private readonly MemoryManager _memory = new();
    private readonly ResourceManager _manager;

    private LabelBoundaryScene(int mode, MapPoint point, Vector2 offset, bool overflow)
    {
        var builder = new PathBuilder2D();
        builder.MoveTo(new(0, 0));
        builder.LineTo(new(20, 0));
        builder.LineTo(new(20, 10));
        builder.LineTo(new(0, 10));
        builder.Close();
        var layout = TextLayout2D.FromDrawings("Label", new(0, 0, 20, 10), new(0, 0, 20, 10), 1, [new TextGeometry2D(builder.Build(), PaintGraph2D.Solid(new(0, 0, 0, 1)))]);
        var labels = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Label"] = layout }, offset: offset);
        var style = new MapStyle("boundary", "v1", new(1, 1, 1, 1), [MapStyleLayer.Labels("poi", labels)]);
        _manager = new ResourceManager("boundary", new Source(), [new Stage(point, mode == 3)], _memory, new Runtime());
        var options = new MapSessionOptions { SelectVisibleTiles = mode == 1, MaxPendingTiles = overflow ? 1 : 16, MaxPrefetchTiles = 0, PrefetchRadius = 0, MaxFallbackDepth = 1 };
        var tiles = new Tiles(mode == 3 ? 0 : 1);
        Map = mode >= 2 ? new(_manager, tiles, style, options) : new(_manager, tiles, style, options, mode == 0 ? [new(1, 0, 1)] : [new(1, 0, 1), new(1, 1, 1)]);
        Map.SetViewport(new(512, 128));
        Map.SetCamera(new(90, -66.51326044311186, 1));
    }

    internal MapSession Map { get; }

    public async ValueTask DisposeAsync()
    {
        await Map.DisposeAsync();
        await _manager.DisposeAsync();
        await _memory.DisposeAsync();
    }

    internal static async Task<LabelBoundaryScene> CreateAsync(int mode, MapPoint point, Vector2? offset = null, bool overflow = false)
    {
        var scene = new LabelBoundaryScene(mode, point, offset ?? new(8, 0), overflow);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        do
        {
            scene.Map.Advance();
            await Task.Delay(1, deadline.Token);
        }
        while (!overflow && (scene.Map.PublishedTiles < (mode == 1 || mode == 2 ? 2 : 1) || scene.Map.InFlightTiles > 0));
        return scene;
    }

    internal DrawList2D Record()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        Map.Record(canvas);
        return canvas.End();
    }

    private sealed class Tiles(int minimum) : MapTileSet("boundary", "v1", "boundary", minimum, 2, "handmade", new("boundary"))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new($"boundary/{id.Zoom}/{id.X}/{id.Y}");
    }

    private sealed class Stage(MapPoint point, bool parent) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            string[] address = context.Address.Id.Value!.Split('/');
            if (parent && address[1] != "0")
            {
                throw new InvalidDataException("Child unavailable; test ancestor fallback.");
            }

            bool hasPoint = parent || (address[2] == "0" && address[3] == "1");
            var feature = new MapTileFeature(1, MapGeometryType.Point, [new([point], false)], [new("name", "Label")]);
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, hasPoint ? [feature] : [])], "v1", 128, 128));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }

    private sealed class Source : IResourceSource
    {
        public ValueTask<ResourceSourceSnapshot> OpenSnapshotAsync(ResourceId id, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public ValueTask<string?> GetRevisionAsync(ResourceId id, CancellationToken cancellationToken = default) => ValueTask.FromResult<string?>("v1");
    }

    private sealed class Runtime : IResourceRuntime, IResourceExecutor
    {
        public IResourceExecutor Executor => this;

        public ValueTask BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken) => context.ExecuteAsync(cancellationToken);

        public ValueTask ReleaseAsync(IResourceStage stage, IResourceRuntime runtime, object resource) => stage.ReleaseAsync(resource, runtime);
    }
}
