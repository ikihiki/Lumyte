using System.Numerics;
using System.Text;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Maps.Mvt;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Decoded PBF alpha bytes reach existing native SDF rendering under actual consuming submission pins.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Two packed glyph fields preserve source rectangles, tint, independent halo alpha and retained replay.</summary>
    /// <returns>Twelve readbacks at three DPI scales with actual atlas-use retirement.</returns>
    [Trait("Execution", "Gpu")]
    [MapGpuFact]
    public async Task PreparedGlyphAtlasPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        MapLibreGlyphRange range = GlyphAtlasRange();
        var encoding = new MapSpriteSdfEncoding(8, 0.75f, 2);
        var atlas = MapLibreGlyphAtlas.Prepare([range], 40, 20, encoding);
        await using MapSpriteAtlasOwner owner = await UploadGlyphAtlasAsync(device, atlas);
        foreach (float dpi in new[] { 1f, 1.5f, 2f })
        {
            foreach (bool halo in new[] { false, true })
            {
                using MapSpriteAtlasUse use = owner.BeginUse();
                string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"glyphs\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"icon-image\":[\"get\",\"glyph\"],\"icon-size\":3},\"paint\":{\"icon-color\":\"green\",\"icon-opacity\":0.5" + (halo ? ",\"icon-halo-color\":\"blue\",\"icon-halo-width\":3" : string.Empty) + "}}]}";
                json = json.Replace("\"green\"", "\"#00ff00\"", StringComparison.Ordinal);
                MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", use.Sprites);
                var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                await using var memory = new MemoryManager();
                await using var manager = new ResourceManager("glyph-atlas-gpu", new Source(), [new GlyphAtlasStage()], memory, new Runtime());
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
                DrawList2D recorded = canvas.End();
                var replay = new Canvas2D();
                replay.Begin();
                replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                replay.Replay(recorded);
                byte[] pixels = await RenderAsync(device, replay.End(), null, dpi, spriteUse: use);
                Pixel(pixels, dpi, 200, 64, 0, 188, halo ? (byte)137 : (byte)0);
                Pixel(pixels, dpi, 320, 64, 0, 188, halo ? (byte)137 : (byte)0);
                Pixel(pixels, dpi, 213, 64, 0, 0, halo ? (byte)188 : (byte)0);
                Pixel(pixels, dpi, 327, 64, 0, 0, halo ? (byte)188 : (byte)0);
                Pixel(pixels, dpi, 217, 64, 0, 0, 0);
                Pixel(pixels, dpi, 331, 64, 0, 0, 0);
                using MapSpriteAtlasUse retainedUse = owner.BeginUse();
                using var scene = new DrawingScene2D();
                DrawingNodeId2D node = scene.Insert(scene.Root, 0, recorded);
                scene.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                using DrawingSceneReadLease2D borrow = scene.Borrow();
                Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi, spriteUse: retainedUse));
            }
        }
    }

    private static MapLibreGlyphRange GlyphAtlasRange()
    {
        byte[] Field(int number, byte[] value) => GlyphAtlasJoin(GlyphAtlasVarint((uint)((number << 3) | 2)), GlyphAtlasVarint((uint)value.Length), value);
        byte[] Number(int number, uint value) => GlyphAtlasJoin(GlyphAtlasVarint((uint)(number << 3)), GlyphAtlasVarint(value));
        byte[] Glyph(uint id, double low, double high)
        {
            byte[] bitmap = new byte[256];
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    double distance = Math.Min(Math.Min(x + 0.5 - low, high - (x + 0.5)), Math.Min(y + 0.5 - low, high - (y + 0.5)));
                    bitmap[(y * 16) + x] = (byte)Math.Clamp(Math.Round((0.75 + (distance / 8)) * 255), 0, 255);
                }
            }

            return GlyphAtlasJoin(Number(1, id), Field(2, bitmap), Number(3, 10), Number(4, 10), Number(5, 0), Number(6, 0), Number(7, 10));
        }

        byte[] bytes = Field(1, GlyphAtlasJoin(Field(1, Encoding.UTF8.GetBytes("Test Glyphs")), Field(2, Encoding.UTF8.GetBytes("0-255")), Field(3, Glyph(65, 4, 12)), Field(3, Glyph(66, 6, 10))));
        return MapLibreGlyphDecoder.Decode(bytes, "Test Glyphs", 0, new("glyph-gpu"));
    }

    private static async Task<MapSpriteAtlasOwner> UploadGlyphAtlasAsync(VulkanDevice device, MapLibreGlyphAtlas atlas)
    {
        IGraphicsTexture texture = device.CreateTexture(new() { Width = (uint)atlas.Width, Height = (uint)atlas.Height, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination | TextureUsage.Sampled });
        uint alignment = device.GetTextureCopyLayout(texture.Format).BytesPerRowAlignment;
        uint rowBytes = (uint)atlas.Width * 4;
        int pitch = checked((int)(((rowBytes + alignment - 1) / alignment) * alignment));
        byte[] padded = new byte[pitch * atlas.Height];
        for (int y = 0; y < atlas.Height; y++)
        {
            atlas.Pixels.AsSpan(y * atlas.Width * 4, atlas.Width * 4).CopyTo(padded.AsSpan(y * pitch));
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
            commands.CopyBufferToTexture(new() { Buffer = upload.SliceElements(0, upload.Count), BytesPerRow = (uint)pitch, RowsPerImage = (uint)atlas.Height }, new() { Texture = texture, Width = (uint)atlas.Width, Height = (uint)atlas.Height });
            commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.CopyDestination, AfterState = TextureState.Sampled, Before = write, After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead) });
            commands.Finish();
            using IGraphicsSubmission submitted = device.Queue.Submit([commands]);
            await submitted.WaitAsync();
        }

        IGraphicsTextureView view = texture.CreateView();
        IGraphicsSampler sampler = device.CreateSampler(new() { MinFilter = FilterMode.Linear, MagFilter = FilterMode.Linear, MipmapFilter = FilterMode.Nearest });
        return MapSpriteAtlasOwner.AdoptSdfUploaded(texture, view, sampler, atlas.Manifest, atlas.Encoding);
    }

    private static byte[] GlyphAtlasJoin(params byte[][] parts) => parts.SelectMany(part => part).ToArray();

    private static byte[] GlyphAtlasVarint(uint value)
    {
        var bytes = new List<byte>();
        do
        {
            byte current = (byte)(value & 127);
            value >>= 7;
            bytes.Add(value == 0 ? current : (byte)(current | 128));
        }
        while (value != 0);
        return bytes.ToArray();
    }

    private sealed class GlyphAtlasStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var first = new MapTileFeature(1, MapGeometryType.Point, [new([new(400, 512)], false)], [new("glyph", "g65")]);
            var second = new MapTileFeature(2, MapGeometryType.Point, [new([new(640, 512)], false)], [new("glyph", "g66")]);
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, [first, second])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
