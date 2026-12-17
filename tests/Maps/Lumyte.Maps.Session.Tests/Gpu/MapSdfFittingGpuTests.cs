using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual explicit-profile SDF fitting without treating field alpha as image opacity.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Analytic alpha fields retain tint and opacity through anisotropic and content-aware piecewise fitting.</summary>
    /// <returns>Completed actual Vulkan interior/exterior readback assertions under an atlas-use fence.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task SdfFittedPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        IGraphicsTexture texture = device.CreateTexture(new() { Width = 10, Height = 10, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination | TextureUsage.Sampled });
        uint alignment = device.GetTextureCopyLayout(texture.Format).BytesPerRowAlignment;
        uint pitch = ((40 + alignment - 1) / alignment) * alignment;
        byte[] padded = new byte[pitch * 10];
        for (int y = 0; y < 10; y++)
        {
            for (int x = 0; x < 10; x++)
            {
                double distance = Math.Min(Math.Min(x + 0.5 - 2.5, 7.5 - (x + 0.5)), Math.Min(y + 0.5 - 2.5, 7.5 - (y + 0.5)));
                padded[((int)pitch * y) + (x * 4) + 3] = (byte)Math.Clamp(Math.Round((0.75 + (distance / 8)) * 255), 0, 255);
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
            commands.CopyBufferToTexture(new() { Buffer = upload.SliceElements(0, upload.Count), BytesPerRow = pitch, RowsPerImage = 10 }, new() { Texture = texture, Width = 10, Height = 10 });
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.CopyDestination, AfterState = TextureState.Sampled, Before = write, After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead) });
            commands.Finish();
            using IGraphicsSubmission submitted = device.Queue.Submit([commands]);
            await submitted.WaitAsync();
        }

        IGraphicsTextureView view = texture.CreateView();
        IGraphicsSampler sampler = device.CreateSampler(new() { MinFilter = FilterMode.Linear, MagFilter = FilterMode.Linear, MipmapFilter = FilterMode.Nearest });
        var manifest = MapLibreSpriteManifest.Parse("""{"affine":{"x":0,"y":0,"width":10,"height":10,"sdf":true},"frame":{"x":0,"y":0,"width":10,"height":10,"sdf":true,"content":[3,3,7,7],"stretchX":[[3,7]],"stretchY":[[3,7]]}}""", 10, 10);
        await using var owner = MapSpriteAtlasOwner.AdoptSdfUploaded(texture, view, sampler, manifest, new(8, 0.75f, 2));
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (string name in new[] { "affine", "frame" })
            {
                foreach (int rotation in new[] { 0, 90 })
                {
                    foreach (float opacity in new[] { 1f, 0.5f })
                    {
                        using MapSpriteAtlasUse use = owner.BeginUse();
                        string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"mask\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":\"" + name + "\",\"icon-text-fit\":\"both\",\"icon-rotate\":" + rotation + ",\"icon-text-fit-padding\":[4,4,4,4],\"text-font\":[\"Test Font\"],\"text-field\":\"Point\"},\"paint\":{\"icon-color\":[\"case\",[\"has\",\"name\"],\"#00ff00\",\"red\"],\"icon-opacity\":" + opacity.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"text-opacity\":0}}]}";
                        var texts = new Dictionary<string, MapLibreTextCatalog> { ["mask"] = new(new Dictionary<string, TextLayout2D> { ["Point"] = RectangleLayout("Point", 1) }, ["Test Font"]) };
                        MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", use.Sprites, texts);
                        await using var memory = new MemoryManager();
                        await using var manager = new ResourceManager("sdf-fit-gpu", new Source(), [new CartographicStage()], memory, new Runtime());
                        await using var map = new MapSession(manager, new CartographicTiles(), new(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers), new(), [new(0, 0, 0)]);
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
                        byte[] pixels = await RenderAsync(device, canvas.End(), null, dpi, spriteUse: use);
                        byte green = opacity == 1 ? (byte)255 : (byte)188;
                        FittedPixel(256, 64, 0, green, 0);
                        FittedPixel(251, 64, 0, green, 0);
                        FittedPixel(261, 64, 0, green, 0);
                        FittedPixel(245, 64, 0, name == "frame" ? green : (byte)0, 0);
                        FittedPixel(267, 64, 0, name == "frame" ? green : (byte)0, 0);
                        FittedPixel(256, 57, 0, name == "frame" ? green : (byte)0, 0);
                        FittedPixel(256, 71, 0, name == "frame" ? green : (byte)0, 0);
                        FittedPixel(236, 64, 0, 0, 0);
                        FittedPixel(276, 64, 0, 0, 0);
                        FittedPixel(256, 50, 0, 0, 0);

                        void FittedPixel(int x, int y, byte red, byte greenChannel, byte blue)
                            => Pixel(pixels, dpi, rotation == 0 ? x : 320 - y, rotation == 0 ? y : x - 192, red, greenChannel, blue);
                    }
                }
            }
        }
    }
}
