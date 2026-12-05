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
        var manifest = MapLibreSpriteManifest.Parse("""{"panel":{"x":0,"y":0,"width":16,"height":16,"pixelRatio":2,"stretchX":[[4,12]],"stretchY":[[4,12]]},"bands":{"x":0,"y":0,"width":16,"height":16,"pixelRatio":2,"stretchX":[[4,6],[10,12]],"stretchY":[[4,6],[10,12]]}}""", 16, 16);
        await using var atlas = MapSpriteAtlasOwner.AdoptUploaded(texture, view, sampler, manifest);
        foreach ((float dpi, bool multiband) in new[] { (1f, false), (1.5f, false), (2f, false), (1f, true), (1.5f, true), (2f, true) })
        {
            foreach (int scale in new[] { 1, 2 })
            {
                foreach (float opacity in new[] { 1f, 0.5f })
                {
                    using var use = MapSpriteCatalogUse.Acquire(new Dictionary<string, MapSpriteAtlasOwner> { ["default"] = atlas });
                    string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"panel\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"panel\",\"icon-size\":" + scale + ",\"icon-text-fit\":\"both\",\"icon-text-fit-padding\":[4,4,4,4],\"text-font\":[\"Test Font\"],\"text-field\":\"Point\"},\"paint\":{\"text-opacity\":0,\"icon-opacity\":" + opacity.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}}]}";
                    if (multiband)
                    {
                        json = json.Replace("\"icon-image\":\"panel\"", "\"icon-image\":\"bands\"", StringComparison.Ordinal);
                    }

                    var texts = new Dictionary<string, MapLibreTextCatalog> { ["panel"] = new(new Dictionary<string, TextLayout2D> { ["Point"] = RectangleLayout("Point", 1) }, ["Test Font"]) };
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
                    Pixel(pixels, dpi, 243, 56, solid, 0, 0);
                    Pixel(pixels, dpi, 256, 56, 0, solid, 0);
                    Pixel(pixels, dpi, 269, 56, 0, 0, solid);
                    Pixel(pixels, dpi, 243, 64, solid, solid, 0);
                    Pixel(pixels, dpi, 269, 64, solid, 0, solid);
                    Pixel(pixels, dpi, 243, 72, 0, 0, solid);
                    Pixel(pixels, dpi, 256, 72, 0, solid, solid);
                    Pixel(pixels, dpi, 269, 72, solid, solid, solid);
                    Pixel(pixels, dpi, 256, 64, 0, half, half);
                    for (int x = 250; x <= 262; x++)
                    {
                        Pixel(pixels, dpi, x, 64, 0, half, half);
                    }

                    Pixel(pixels, dpi, 245, 56, scale == 1 ? (byte)0 : solid, scale == 1 ? solid : (byte)0, 0);
                    Pixel(pixels, dpi, 240, 64, 0, 0, 0);
                    Pixel(pixels, dpi, 256, 54, 0, 0, 0);
                }
            }
        }
    }
}
