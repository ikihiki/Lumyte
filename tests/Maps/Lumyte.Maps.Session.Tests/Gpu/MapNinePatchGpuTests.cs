using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual bordered atlas fitting without pixel copies or new GPU ownership.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Source borders keep intrinsic scaled widths while the center stretches, including translucent seams.</summary>
    /// <returns>Actual nine-patch readback and confirmed source retirement.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task NinePatchSpritePixelsAsync()
    {
        using var device = VulkanDevice.Create();
        IGraphicsTexture texture = device.CreateTexture(new() { Width = 16, Height = 16, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.CopyDestination | TextureUsage.Sampled });
        byte[][] colors = [[255, 0, 0, 255], [0, 255, 0, 255], [0, 0, 255, 255], [255, 255, 0, 255], [0, 255, 255, 128], [255, 0, 255, 255], [0, 0, 255, 255], [0, 255, 255, 255], [255, 255, 255, 255]];
        byte[] rgba = new byte[16 * 16 * 4];
        for (int y = 0; y < 16; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                int column = x < 4 ? 0 : x < 12 ? 1 : 2;
                int row = y < 4 ? 0 : y < 12 ? 1 : 2;
                colors[(row * 3) + column].CopyTo(rgba, ((y * 16) + x) * 4);
            }
        }

        uint alignment = device.GetTextureCopyLayout(texture.Format).BytesPerRowAlignment;
        uint pitch = ((64 + alignment - 1) / alignment) * alignment;
        byte[] padded = new byte[pitch * 16];
        for (int row = 0; row < 16; row++)
        {
            rgba.AsSpan(row * 64, 64).CopyTo(padded.AsSpan(row * (int)pitch));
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
            commands.CopyBufferToTexture(new() { Buffer = upload.SliceElements(0, upload.Count), BytesPerRow = pitch, RowsPerImage = 16 }, new() { Texture = texture, Width = 16, Height = 16 });
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.CopyDestination, AfterState = TextureState.Sampled, Before = write, After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead) });
            commands.Finish();
            using IGraphicsSubmission submitted = device.Queue.Submit([commands]);
            await submitted.WaitAsync();
        }

        IGraphicsTextureView view = texture.CreateView();
        IGraphicsSampler sampler = device.CreateSampler(new() { MinFilter = FilterMode.Nearest, MagFilter = FilterMode.Nearest, MipmapFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge });
        var manifest = MapLibreSpriteManifest.Parse("""{"panel":{"x":0,"y":0,"width":16,"height":16,"pixelRatio":2,"stretchX":[[4,12]],"stretchY":[[4,12]]},"bands":{"x":0,"y":0,"width":16,"height":16,"pixelRatio":2,"stretchX":[[4,6],[10,12]],"stretchY":[[4,6],[10,12]]},"content":{"x":0,"y":0,"width":16,"height":16,"pixelRatio":2,"content":[4,4,12,12],"stretchX":[[4,12]],"stretchY":[[4,12]]}}""", 16, 16);
        await using var atlas = MapSpriteAtlasOwner.AdoptUploaded(texture, view, sampler, manifest);
        foreach ((float dpi, int profile) in new[] { (1f, 0), (1.5f, 0), (2f, 0), (1f, 1), (1.5f, 1), (2f, 1), (1f, 2), (1.5f, 2), (2f, 2) })
        {
            foreach (int scale in new[] { 1, 2 })
            {
                foreach (float opacity in new[] { 1f, 0.5f })
                {
                    using var use = MapSpriteCatalogUse.Acquire(new Dictionary<string, MapSpriteAtlasOwner> { ["default"] = atlas });
                    string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"panel\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"panel\",\"icon-size\":" + scale + ",\"icon-text-fit\":\"both\",\"icon-text-fit-padding\":[4,4,4,4],\"text-font\":[\"Test Font\"],\"text-field\":\"Point\"},\"paint\":{\"text-opacity\":0,\"icon-opacity\":" + opacity.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}}]}";
                    if (profile != 0)
                    {
                        json = json.Replace("\"icon-image\":\"panel\"", profile == 1 ? "\"icon-image\":\"bands\"" : "\"icon-image\":\"content\"", StringComparison.Ordinal);
                    }

                    json = json.Replace("\"icon-text-fit\":\"both\"", "\"icon-text-fit\":\"both\",\"icon-anchor\":\"bottom-right\",\"icon-offset\":[\"case\",[\"has\",\"name\"],[\"literal\",[3,-2]],[\"literal\",[3,-2]]]", StringComparison.Ordinal);
                    json = json.Replace("\"text-opacity\":0", "\"text-opacity\":0,\"text-translate\":[-30,8],\"icon-translate\":[\"step\",[\"zoom\"],[\"literal\",[12,-4]],1,[\"literal\",[20,4]]]", StringComparison.Ordinal);
                    json = json.Replace("\"text-field\":\"Point\"", "\"text-field\":\"Point\",\"text-pitch-alignment\":\"auto\",\"icon-pitch-alignment\":\"viewport\"", StringComparison.Ordinal);
                    var texts = new Dictionary<string, MapLibreTextCatalog> { ["panel"] = new(new Dictionary<string, TextLayout2D> { ["Point"] = RectangleLayout("Point", 1) }, ["Test Font"]) };
                    string rotatedSlices = json.Replace("\"icon-text-fit\":\"both\"", "\"icon-text-fit\":\"both\",\"icon-rotate\":30", StringComparison.Ordinal);
                    Assert.Single(MapLibreStyle.ParseWithRasterIcons(rotatedSlices, "cartographic-gpu", "v1", "osm", use.Sprites, texts).Layers);
                    MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", use.Sprites, texts);
                    var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                    await using var memory = new MemoryManager();
                    await using var manager = new ResourceManager("nine-patch-gpu", new Source(), [new CartographicStage()], memory, new Runtime());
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
                    byte solid = opacity == 1 ? (byte)255 : (byte)188;
                    byte half = opacity == 1 ? (byte)188 : (byte)137;
                    int left = profile == 2 ? 242 - (2 * scale) : 242;
                    int top = profile == 2 ? 55 - (2 * scale) : 55;
                    int right = profile == 2 ? 270 + (2 * scale) : 270;
                    int bottom = profile == 2 ? 73 + (2 * scale) : 73;
                    TranslatedPixel(left + 1, top + 1, solid, 0, 0);
                    TranslatedPixel(256, top + 1, 0, solid, 0);
                    TranslatedPixel(right - 1, top + 1, 0, 0, solid);
                    TranslatedPixel(left + 1, 64, solid, solid, 0);
                    TranslatedPixel(right - 1, 64, solid, 0, solid);
                    TranslatedPixel(left + 1, bottom - 1, 0, 0, solid);
                    TranslatedPixel(256, bottom - 1, 0, solid, solid);
                    TranslatedPixel(right - 1, bottom - 1, solid, solid, solid);
                    TranslatedPixel(256, 64, 0, half, half);
                    for (int x = 250; x <= 262; x++)
                    {
                        TranslatedPixel(x, 64, 0, half, half);
                    }

                    TranslatedPixel(left + 3, top + 1, scale == 1 ? (byte)0 : solid, scale == 1 ? solid : (byte)0, 0);
                    TranslatedPixel(left - 2, 64, 0, 0, 0);
                    TranslatedPixel(256, top - 1, 0, 0, 0);

                    void TranslatedPixel(int x, int y, byte r, byte g, byte b) => Pixel(pixels, dpi, x + 12 + (3 * scale), y - 4 - (2 * scale), r, g, b);
                }
            }
        }
    }
}
