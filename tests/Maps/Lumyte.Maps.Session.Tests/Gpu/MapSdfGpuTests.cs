using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Actual native alpha-distance and explicitly encoded sprite importer proof.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Alpha distance, arbitrary contour, source isolation, tint and opacity survive rotation and DPI changes.</summary>
    /// <returns>Completed software-Vulkan readback assertions with all resources retained through submission completion.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task AlphaSdfContourPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        IGraphicsTexture texture = device.CreateTexture(new() { Width = 4, Height = 2, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination | TextureUsage.Sampled });
        byte[] row = [255, 0, 0, 255, 255, 0, 0, 255, 0, 0, 0, 160, 0, 0, 0, 255];
        uint alignment = device.GetTextureCopyLayout(texture.Format).BytesPerRowAlignment;
        uint pitch = ((16 + alignment - 1) / alignment) * alignment;
        byte[] padded = new byte[pitch * 2];
        row.CopyTo(padded, 0);
        row.CopyTo(padded, (int)pitch);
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
            commands.CopyBufferToTexture(new() { Buffer = upload.SliceElements(0, upload.Count), BytesPerRow = pitch, RowsPerImage = 2 }, new() { Texture = texture, Width = 4, Height = 2 });
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.CopyDestination, AfterState = TextureState.Sampled, Before = write, After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead) });
            commands.Finish();
            using IGraphicsSubmission submitted = device.Queue.Submit([commands]);
            await submitted.WaitAsync();
        }

        IGraphicsTextureView view = texture.CreateView();
        IGraphicsSampler sampler = device.CreateSampler(new() { MinFilter = FilterMode.Linear, MagFilter = FilterMode.Linear, MipmapFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge });
        var manifest = MapLibreSpriteManifest.Parse("""{"mask":{"x":2,"y":0,"width":2,"height":2,"sdf":true}}""", 4, 2);
        await using var owner = MapSpriteAtlasOwner.AdoptSdfUploaded(texture, view, sampler, manifest, new(8, 0.75f));
        var pattern = new ImagePattern2D { View = view, Source = new(2, 0, 2, 2), PatternToLocal = Matrix3x2.CreateScale(16) };
        foreach (float contour in new[] { 0.5f, 0.75f })
        {
            foreach (float dpi in new[] { 1f, 2f })
            {
                foreach (int rotation in new[] { 0, 90 })
                {
                    using MapSpriteAtlasUse use = owner.BeginUse();
                    var canvas = new Canvas2D();
                    canvas.Begin();
                    canvas.FillRect(new(0, 0, 512, 128), new Lumyte.Mathematics.Colors.SRgba<float>(0, 0, 0, 1));
                    canvas.ConcatTransform(Matrix3x2.CreateRotation(rotation * MathF.PI / 180) * Matrix3x2.CreateTranslation(256, 64));
                    var mask = PaintGraph2D.DistanceField(pattern, 8, PaintGraph2D.Solid(new(0, 1, 0, 0.5f)), DistanceFieldMode2D.Alpha, contour);
                    canvas.FillRect(new(0, 0, 32, 32), mask);
                    byte[] pixels = await RenderAsync(device, canvas.End(), null, dpi, spriteUse: use);
                    Pixel(pixels, dpi, rotation == 0 ? 264 : 240, rotation == 0 ? 80 : 72, 0, contour == 0.5f ? (byte)188 : (byte)0, 0);
                    Pixel(pixels, dpi, rotation == 0 ? 280 : 240, rotation == 0 ? 80 : 88, 0, 188, 0);
                    Pixel(pixels, dpi, 300, 64, 0, 0, 0);
                }
            }
        }

        foreach (float opacity in new[] { 0.5f, 1f })
        {
            foreach (float dpi in new[] { 1f, 2f })
            {
                foreach (int rotation in new[] { 0, 90 })
                {
                    using MapSpriteAtlasUse use = owner.BeginUse();
                    string json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"mask","type":"symbol","source":"osm","source-layer":"poi","layout":{"icon-image":"mask","icon-size":16,"icon-rotate":ROTATION},"paint":{"icon-color":["case",["has","name"],"#00ff00","red"],"icon-opacity":["case",["has","name"],OPACITY,0]}}]}""".Replace("ROTATION", rotation.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal).Replace("OPACITY", opacity.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
                    MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", use.Sprites);
                    var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                    await using var memory = new MemoryManager();
                    await using var manager = new ResourceManager("sdf-icon-gpu", new Source(), [new CartographicStage()], memory, new Runtime());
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
                    byte[] pixels = await RenderAsync(device, canvas.End(), null, dpi, spriteUse: use);
                    Pixel(pixels, dpi, rotation == 0 ? 248 : 256, rotation == 0 ? 64 : 56, 0, 0, 0);
                    Pixel(pixels, dpi, rotation == 0 ? 264 : 256, rotation == 0 ? 64 : 72, 0, opacity == 1 ? (byte)255 : (byte)188, 0);
                    Pixel(pixels, dpi, 232, 64, 0, 0, 0);
                }
            }
        }
    }
}
