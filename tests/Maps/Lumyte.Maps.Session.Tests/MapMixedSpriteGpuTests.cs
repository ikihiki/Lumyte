using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Distinct color/signed-distance views share one pinned prepared namespace catalog.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Color pixels stay untinted, selected fields use tint, and color patterns ignore unselected fields.</summary>
    /// <returns>Actual two-owner submission-retired readbacks at three DPI scales.</returns>
    [Trait("Execution", "Gpu")]
    [MapGpuFact]
    public async Task MixedSpriteCatalogPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        await using MapSpriteAtlasOwner color = await PrepareMixedAtlasAsync(device, false);
        await using MapSpriteAtlasOwner field = await PrepareMixedAtlasAsync(device, true);
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (int profile in new[] { 0, 1, 2, 3 })
            {
                using var use = MapSpriteCatalogUse.Acquire(new Dictionary<string, MapSpriteAtlasOwner> { ["color"] = color, ["sdf"] = field });
                bool pattern = profile == 1;
                string json = pattern
                    ? "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"pattern\",\"type\":\"background\",\"paint\":{\"background-pattern\":\"color:icon\",\"background-opacity\":0.5}}]}"
                    : "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"mixed\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":[\"get\",\"kind\"],\"icon-size\":4},\"paint\":{\"icon-color\":\"#00ff00\",\"icon-opacity\":0.5}}]}";
                if (profile >= 2)
                {
                    json = json.Replace("\"icon-opacity\":0.5", "\"icon-opacity\":0.5,\"icon-halo-color\":\"blue\",\"icon-halo-width\":4" + (profile == 3 ? ",\"icon-halo-blur\":2" : string.Empty), StringComparison.Ordinal);
                }

                MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", use.Sprites);
                var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                await using var memory = new MemoryManager();
                await using var manager = new ResourceManager("mixed-atlas-gpu", new Source(), [new MixedSpriteStage()], memory, new Runtime());
                await using var map = new MapSession(manager, new CartographicTiles(), style, new(), [new(0, 0, 0)]);
                map.SetViewport(new(512, 128));
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                while (map.PublishedTiles != 1)
                {
                    map.Advance();
                    await Task.Delay(1, deadline.Token);
                }

                var canvas = new Canvas2D();
                canvas.Begin();
                map.Record(canvas);
                byte[] pixels = await RenderAsync(device, canvas.End(), null, dpi, spriteCatalogUse: use);
                Pixel(pixels, dpi, 200, 64, 137, 0, 0);
                Pixel(pixels, dpi, 320, 64, pattern ? (byte)137 : (byte)0, pattern ? (byte)0 : (byte)188, profile >= 2 ? (byte)137 : (byte)0);
                Pixel(pixels, dpi, 180, 64, pattern ? (byte)137 : (byte)0, 0, 0);
                Pixel(pixels, dpi, 350, 64, pattern ? (byte)137 : (byte)0, 0, 0);
                Pixel(pixels, dpi, 308, 64, pattern ? (byte)137 : (byte)0, 0, profile >= 2 ? (byte)188 : (byte)0);
            }
        }
    }

    private static async Task<MapSpriteAtlasOwner> PrepareMixedAtlasAsync(VulkanDevice device, bool sdf)
    {
        int side = sdf ? 10 : 2;
        IGraphicsTexture texture = device.CreateTexture(new() { Width = (uint)side, Height = (uint)side, Format = sdf ? TextureFormat.Rgba8Unorm : TextureFormat.Rgba8Srgb, Usage = TextureUsage.CopyDestination | TextureUsage.Sampled });
        uint alignment = device.GetTextureCopyLayout(texture.Format).BytesPerRowAlignment;
        uint rowBytes = (uint)side * 4;
        int pitch = checked((int)(((rowBytes + alignment - 1) / alignment) * alignment));
        byte[] padded = new byte[pitch * side];
        for (int y = 0; y < side; y++)
        {
            for (int x = 0; x < side; x++)
            {
                int offset = (y * pitch) + (x * 4);
                if (sdf)
                {
                    double distance = Math.Min(Math.Min(x + 0.5 - 2.5, 7.5 - (x + 0.5)), Math.Min(y + 0.5 - 2.5, 7.5 - (y + 0.5)));
                    padded[offset + 3] = (byte)Math.Clamp(Math.Round((0.75 + (distance / 8)) * 255), 0, 255);
                }
                else
                {
                    padded[offset] = 255;
                    padded[offset + 3] = 128;
                }
            }
        }

        using (IGraphicsBuffer<byte> upload = device.CreateBuffer<byte>(new() { Count = (ulong)padded.Length, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload }))
        using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
        {
            await upload.MapAsync();
            upload.CopyFrom(padded);
            upload.Unmap();
            var read = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
            var write = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
            commands.Barrier(new BufferBarrierDesc<byte> { Buffer = upload.SliceElements(0, upload.Count), Before = new(PipelineStage.Host, ResourceAccess.HostWrite), After = read });
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.CopyDestination, Before = default, After = write });
            commands.CopyBufferToTexture(new() { Buffer = upload.SliceElements(0, upload.Count), BytesPerRow = (uint)pitch, RowsPerImage = (uint)side }, new() { Texture = texture, Width = (uint)side, Height = (uint)side });
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.CopyDestination, AfterState = TextureState.Sampled, Before = write, After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead) });
            commands.Finish();
            using IGraphicsSubmission submitted = device.Queue.Submit([commands]);
            await submitted.WaitAsync();
        }

        IGraphicsTextureView view = texture.CreateView();
        IGraphicsSampler sampler = device.CreateSampler(new() { MinFilter = sdf ? FilterMode.Linear : FilterMode.Nearest, MagFilter = sdf ? FilterMode.Linear : FilterMode.Nearest, MipmapFilter = FilterMode.Nearest });
        var manifest = MapLibreSpriteManifest.Parse(sdf ? "{\"mask\":{\"x\":0,\"y\":0,\"width\":10,\"height\":10,\"sdf\":true}}" : "{\"icon\":{\"x\":0,\"y\":0,\"width\":2,\"height\":2}}", side, side);
        return sdf ? MapSpriteAtlasOwner.AdoptSdfUploaded(texture, view, sampler, manifest, new(8, 0.75f, 2))
            : MapSpriteAtlasOwner.AdoptUploaded(texture, view, sampler, manifest);
    }

    private sealed class MixedSpriteStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var bitmap = new MapTileFeature(1, MapGeometryType.Point, [new([new(400, 512)], false)], [new("kind", "color:icon")]);
            var field = new MapTileFeature(2, MapGeometryType.Point, [new([new(640, 512)], false)], [new("kind", "sdf:mask")]);
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, [bitmap, field])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
