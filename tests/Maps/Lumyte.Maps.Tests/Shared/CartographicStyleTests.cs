using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Memory;
using Lumyte.Resources;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Bounded cartographic paint selection, line work, symbols and text placement.</summary>
public sealed partial class CartographicStyleTests
{
    private static MapStyle ScaledLineStyle(string placement, string size, string halo, string offset = "[0,0]", bool upright = true)
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main", 2) }, ["Test Font"]) };
        string layout = "{\"text-font\":[\"Test Font\"],\"text-field\":\"Main\",\"text-allow-overlap\":true,\"symbol-placement\":\"" + placement + "\",\"symbol-spacing\":128,\"text-max-angle\":180,\"text-size\":" + size + ",\"text-offset\":" + offset + ",\"text-keep-upright\":" + (upright ? "true" : "false") + "}";
        string paint = "{\"text-color\":\"red\",\"text-opacity\":0.5,\"text-halo-color\":\"blue\",\"text-halo-width\":" + halo + "}";
        return MapLibreStyle.Parse("{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":" + layout + ",\"paint\":" + paint + "}]}", "schema", "revision", "osm", null, catalogs);
    }

    private static MapStyle CameraLineStyle(string name, string expression, string placement = "line")
    {
        var catalogs = new Dictionary<string, MapLibreTextCatalog> { ["labels"] = new(new Dictionary<string, TextLayout2D> { ["Main"] = Layout("Main", 2) }, ["Test Font"]) };
        string layout = "{\"text-font\":[\"Test Font\"],\"text-field\":\"{name}\",\"text-allow-overlap\":true,\"symbol-placement\":\"" + placement + "\",\"" + name + "\":" + expression + "}";
        return MapLibreStyle.Parse("{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"labels\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"roads\",\"layout\":" + layout + "}]}", "schema", "revision", "osm", null, catalogs);
    }

    private static TextLayout2D Layout(string text, int glyphs = 1)
    {
        var drawings = new List<TextDrawing2D>();
        for (int index = 0; index < glyphs; index++)
        {
            var builder = new PathBuilder2D();
            builder.MoveTo(new(index * 24, 0));
            builder.LineTo(new((index * 24) + 20, 0));
            builder.LineTo(new((index * 24) + 20, 10));
            builder.Close();
            drawings.Add(new TextGeometry2D(builder.Build(), PaintGraph2D.Solid(new(0, 0, 0, 1))));
        }

        return TextLayout2D.FromDrawings(text, new(0, 0, glyphs * 24, 10), new(0, 0, glyphs * 24, 10), 1, drawings);
    }

    private static DrawList2D Record(MapSession map)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        map.Record(canvas);
        return canvas.End();
    }

    private sealed class Scene : IAsyncDisposable
    {
        private readonly MemoryManager _memory = new();
        private readonly ResourceManager _manager;

        private Scene(MapStyleLayer[] passes, MapSessionOptions? options, int lineCase, MapTileContent? content)
        {
            _manager = new ResourceManager("cartographic", new Source(), [new Stage(lineCase, content)], _memory, new Runtime());
            Map = new(_manager, new Tiles(), new("cartographic", "v1", new(1, 1, 1, 1), passes), options ?? new(), [new(0, 0, 0)]);
            Map.SetViewport(new(256, 256));
        }

        internal MapSession Map { get; }

        public async ValueTask DisposeAsync()
        {
            await Map.DisposeAsync();
            await _manager.DisposeAsync();
            await _memory.DisposeAsync();
        }

        internal static async Task<Scene> CreateAsync(MapStyleLayer[] passes, MapSessionOptions? options = null, int lineCase = 0, MapTileContent? content = null)
        {
            var scene = new Scene(passes, options, lineCase, content);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (scene.Map.PublishedTiles != 1)
            {
                scene.Map.Advance();
                await Task.Delay(1, deadline.Token);
            }

            return scene;
        }
    }

    private sealed class RasterSubmission : IGraphicsSubmission
    {
        public SubmissionStatus Status { get; private set; } = SubmissionStatus.Pending;

        public ValueTask WaitAsync(CancellationToken cancellationToken = default)
            => Status == SubmissionStatus.Completed ? ValueTask.CompletedTask : ValueTask.FromException(new InvalidOperationException("Submission is pending."));

        public void Dispose() => Status = SubmissionStatus.Disposed;

        internal void Complete() => Status = SubmissionStatus.Completed;
    }

    private sealed class RasterTexture : IGraphicsTexture
    {
        public uint Width { get; init; } = 16;

        public uint Height { get; init; } = 16;

        public uint MipLevels => 1;

        public uint ArrayLayers => 1;

        public TextureFormat Format { get; init; } = TextureFormat.Rgba8Unorm;

        public TextureUsage Usage => TextureUsage.Sampled;

        internal bool Disposed { get; private set; }

        internal bool FailNextDispose { get; set; }

        internal int DisposeCount { get; private set; }

        public (uint Width, uint Height) GetMipSize(uint mipLevel) => (Width, Height);

        public IGraphicsTextureView CreateView(TextureViewDesc? desc = null) => new RasterView(this);

        public void Dispose()
        {
            DisposeCount++;
            if (FailNextDispose)
            {
                FailNextDispose = false;
                throw new InvalidOperationException("Retry texture release.");
            }

            Disposed = true;
        }
    }

    private sealed class RasterView(IGraphicsTexture texture) : IGraphicsTextureView
    {
        public IGraphicsTexture Texture => texture;

        public TextureViewInfo Info { get; } = new()
        {
            Format = texture.Format,
            Dimension = TextureViewDimension.D2,
            BaseMipLevel = 0,
            MipLevelCount = 1,
            BaseArrayLayer = 0,
            ArrayLayerCount = 1,
        };

        internal int DisposeCount { get; private set; }

        public void Dispose() => DisposeCount++;
    }

    private sealed class RasterSampler : IGraphicsSampler
    {
        public SamplerDesc Desc { get; } = new();

        internal int DisposeCount { get; private set; }

        public void Dispose() => DisposeCount++;
    }

    private sealed class Tiles() : MapTileSet("cartographic", "v1", "cartographic", 0, 4, "handmade", new("cartographic"))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new($"cartographic/{id.Zoom}/{id.X}/{id.Y}");
    }

    private sealed class Stage(int lineCase, MapTileContent? content) : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            if (content is not null)
            {
                return ValueTask.FromResult(content);
            }

            MapPoint[] linePoints = lineCase switch
            {
                1 => [new(768, 512), new(256, 512)],
                2 => [new(512, 256), new(512, 768)],
                3 => [new(256, 256), new(512, 512), new(768, 256)],
                _ => [new(256, 512), new(768, 512)],
            };
            var line = new MapTileFeature(1, MapGeometryType.LineString, [new(System.Collections.Immutable.ImmutableArray.CreateRange(linePoints), false)], [new("class", "primary"), new("layer", 1L), new("name", "Main")]);
            var polygon = new MapTileFeature(2, MapGeometryType.Polygon, [new([new(200, 200), new(824, 200), new(824, 824), new(200, 824)], false), new([new(400, 400), new(400, 624), new(624, 624), new(624, 400)], true)], [new("name", "Park")]);
            var points = new MapTileFeature(3, MapGeometryType.Point, [new([new(512, 512), new(520, 512)], false)], [new("name", "Cafe")]);
            if (lineCase == 4)
            {
                System.Collections.Immutable.ImmutableArray<MapTileFeature> Ordered(MapTileFeature basis) =>
                    [basis with { Id = 1 }, basis with { Id = 2 }, basis with { Id = 3 }];
                return ValueTask.FromResult(new MapTileContent([new("roads", 1024, Ordered(line)), new("parks", 1024, Ordered(polygon)), new("poi", 1024, Ordered(points))], "v1", 65536, 65536));
            }

            return ValueTask.FromResult(new MapTileContent([new("roads", 1024, [line]), new("parks", 1024, [polygon]), new("poi", 1024, [points])], "v1", 65536, 65536));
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
