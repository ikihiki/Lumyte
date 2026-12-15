using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Mathematics.Colors;
using Lumyte.Resources;
using Lumyte.UI;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Analytic hardware pixels for tile ownership, host DPI, UI parent bounds and overlay order.</summary>
public sealed partial class MapVisualTests
{
    private static void Pixel(byte[] pixels, float dpi, int x, int y, byte red, byte green, byte blue)
    {
        int offset = (((int)(y * dpi) * (int)(512 * dpi)) + (int)(x * dpi)) * 4;
        Assert.InRange(pixels[offset], Math.Max(0, red - 1), Math.Min(255, red + 1));
        Assert.InRange(pixels[offset + 1], Math.Max(0, green - 1), Math.Min(255, green + 1));
        Assert.InRange(pixels[offset + 2], Math.Max(0, blue - 1), Math.Min(255, blue + 1));
        Assert.Equal(255, pixels[offset + 3]);
    }

    private static async Task<byte[]> RenderAsync(IGraphicDevice device, DrawList2D? direct, DrawingSceneReadLease2D? retained, float dpi, MapSpriteAtlasUse? spriteUse = null, MapSpriteCatalogUse? spriteCatalogUse = null)
    {
        uint width = (uint)(512 * dpi);
        uint height = (uint)(128 * dpi);
        using IGraphicsTexture target = device.CreateTexture(new() { Width = width, Height = height, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource });
        using IGraphicsTextureView view = target.CreateView();
        using var renderer = new Renderer2D(device, DrawingCommandRenderers2D.CreateDefault());
        var output = new RenderTarget2D { View = view, PixelScale = dpi, LoadOp = AttachmentLoadOp.Clear, ClearColor = new(1, 0, 1, 1) };
        using PreparedDraw2D? immediate = direct is null ? null : await renderer.PrepareAsync(direct, output);
        using PreparedDrawingFrame2D? frame = retained is null ? null : await renderer.PrepareAsync(retained, output);
        uint alignment = device.GetTextureCopyLayout(TextureFormat.Rgba8Srgb).BytesPerRowAlignment;
        uint pitch = (((width * 4) + alignment - 1) / alignment) * alignment;
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * height, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite);
        var copyRead = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        var copyWrite = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
        commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), Before = default, After = color, BeforeState = TextureState.Undefined, AfterState = TextureState.ColorAttachment });
        if (immediate is not null)
        {
            immediate.Record(commands);
        }
        else
        {
            frame!.Record(commands);
        }

        commands.Barrier(new TextureBarrierDesc { Texture = target, Range = new(0, 1, 0, 1), Before = color, After = copyRead, BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource });
        commands.CopyTextureToBuffer(new() { Texture = target, Width = width, Height = height }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = height });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = copyWrite, After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        spriteUse?.AttachSubmission(submission);
        spriteCatalogUse?.AttachSubmission(submission);
        frame?.AttachSubmission(submission);
        await submission.WaitAsync();
        spriteUse?.Retire();
        spriteCatalogUse?.Retire();
        await readback.MapAsync();
        byte[] padded = new byte[readback.Count];
        readback.CopyTo(padded);
        readback.Unmap();
        commands.Dispose();
        frame?.Retire();
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            padded.AsSpan((int)(y * pitch), (int)(width * 4)).CopyTo(pixels.AsSpan((int)(y * width * 4)));
        }

        return pixels;
    }

    private sealed class OverflowWidget : Compose.Definitions.Widget
    {
        protected override UiElement CreateElement() => new OverflowElement(this);
    }

    private sealed class OverflowElement(OverflowWidget widget) : UiElement<OverflowWidget>(widget)
    {
        protected override bool CacheRetainedDrawing => true;

        protected override System.Numerics.Vector2 LayoutOverride(UiBoxConstraints constraints) => default;

        protected override void OnRecord(DrawingCanvas2D canvas) => canvas.FillRect(new(0, 112, 512, 8), new SRgba<float>(1, 1, 0, 1));
    }

    private sealed class FallbackTiles() : MapTileSet("fallback", "v1", "visual", 1, 2, "handmade", new("fallback"))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new($"fallback/{id.Zoom}/{id.X}/{id.Y}");
    }

    private sealed class FallbackStage : IResourceSourceStage<MapTileContent>
    {
        internal TaskCompletionSource<MapTileContent> Child { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal TaskCompletionSource<MapTileContent> All { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal MapTileContent Content { get; } = CreateContent();

        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            string id = context.Address.Id.Value!;
            return id.StartsWith("fallback/1/", StringComparison.Ordinal)
                ? ValueTask.FromResult(Content) : new(id == "fallback/2/0/0" ? Child.Task : All.Task);
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;

        private static MapTileContent CreateContent()
        {
            var feature = new MapTileFeature(1, MapGeometryType.Polygon, [new([new(-1024, -1024), new(2048, -1024), new(2048, 2048), new(-1024, 2048)], false)], []);
            return new([new("water", 1024, [feature])], "v1", 2048, 4096);
        }
    }

    private sealed class FallbackCompletion(FallbackStage stage) : IDisposable
    {
        public void Dispose()
        {
            stage.Child.TrySetResult(stage.Content);
            stage.All.TrySetResult(stage.Content);
        }
    }

    private sealed class Tiles() : MapTileSet("visual", "v1", "visual", 1, 2, "handmade", new("visual"))
    {
        public override ResourceKey<MapTileContent> GetKey(MapTileId id) => new($"visual/{id.X}");
    }

    private sealed class Stage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            int extent = context.Address.Id.Value!.EndsWith('0') ? 1024 : 8192;
            MapTileFeature area = new(1, MapGeometryType.Polygon, [new([new(-extent, -extent), new(2 * extent, -extent), new(2 * extent, 2 * extent), new(-extent, 2 * extent)], false)], []);
            MapTileFeature road = new(2, MapGeometryType.LineString, [new([new(-extent, extent / 2), new(2 * extent, extent / 2)], false)], []);
            return ValueTask.FromResult(new MapTileContent([new("water", (uint)extent, [area]), new("roads", (uint)extent, [road])], "v1", 2048, 4096));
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
