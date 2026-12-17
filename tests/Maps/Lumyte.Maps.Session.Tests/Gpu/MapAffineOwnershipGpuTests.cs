using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Mathematics.Colors;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Rotated/sheared replay and retained transforms preserve translucent fitted-slice ownership without alpha seams.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Every known interior pixel has exactly one translucent owner across nine slice regions.</summary>
    /// <returns>Twelve readbacks with independent inverse-frame interior oracle and exact retained equality.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task AffineNinePatchOwnershipPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        var manifest = MapLibreSpriteManifest.Parse("{\"panel\":{\"x\":0,\"y\":0,\"width\":8,\"height\":8,\"stretchX\":[[2,6]],\"stretchY\":[[2,6]]}}", 8, 8);
        byte[] rgba = new byte[8 * 8 * 4];
        for (int index = 0; index < 64; index++)
        {
            rgba[index * 4] = 255;
            rgba[(index * 4) + 3] = 128;
        }

        await using MapSpriteUpload upload = await MapSpriteUpload.StartAsync(device, manifest, rgba, rgba.Length + manifest.EstimatedMetadataBytes, 1048576);
        await using MapSpriteAtlasOwner owner = await upload.CompleteAsync();
        using var setup = MapSpriteCatalogUse.AcquireUnqualified([owner]);
        const string Json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"panel","type":"symbol","source":"osm","source-layer":"poi","layout":{"icon-image":"panel","icon-text-fit":"both","icon-text-fit-padding":[4,4,4,4],"text-font":["Test Font"],"text-field":"Point"},"paint":{"icon-opacity":0.5,"text-opacity":0}}]}""";
        var texts = new Dictionary<string, MapLibreTextCatalog> { ["panel"] = new(new Dictionary<string, TextLayout2D> { ["Point"] = RectangleLayout("Point", 1) }, ["Test Font"]) };
        MapStyle imported = MapLibreStyle.ParseWithRasterIcons(Json, "cartographic-gpu", "v1", "osm", setup.Sprites, texts);
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("affine-owners", new Source(), [new CartographicStage()], memory, new Runtime());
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
        DrawList2D draw = canvas.End();
        foreach (bool shear in new[] { false, true })
        {
            Matrix3x2 frame = Matrix3x2.CreateTranslation(-256, -64)
                * (shear ? new Matrix3x2(1, 0.2f, 0.35f, 1, 0, 0) : Matrix3x2.CreateRotation(0.37f))
                * Matrix3x2.CreateTranslation(256.25f, 64);
            Assert.True(Matrix3x2.Invert(frame, out Matrix3x2 inverse));
            var replay = new Canvas2D();
            replay.Begin();
            replay.FillRect(new(0, 0, 512, 128), new SRgba<float>(0, 0, 0, 1));
            replay.ConcatTransform(frame);
            replay.Replay(draw);
            DrawList2D immediate = replay.End();
            using var retained = new DrawingScene2D();
            var background = new Canvas2D();
            background.Begin();
            background.FillRect(new(0, 0, 512, 128), new SRgba<float>(0, 0, 0, 1));
            retained.Insert(retained.Root, 0, background.End());
            DrawingNodeId2D node = retained.Insert(retained.Root, 1, draw);
            retained.SetTransform(node, frame);
            using DrawingSceneReadLease2D borrow = retained.Borrow();
            foreach (float dpi in new[] { 1f, 1.5f, 2f })
            {
                using var first = MapSpriteCatalogUse.AcquireUnqualified([owner]);
                byte[] pixels = await RenderAsync(device, immediate, null, dpi, spriteCatalogUse: first);
                int checks = 0;
                for (int y = 40; y < 88; y++)
                {
                    for (int x = 228; x < 284; x++)
                    {
                        var local = Vector2.Transform(new(((int)(x * dpi) + 0.5f) / dpi, ((int)(y * dpi) + 0.5f) / dpi), inverse);
                        if (local.X > 243 && local.X < 269 && local.Y > 57 && local.Y < 71)
                        {
                            Pixel(pixels, dpi, x, y, 137, 0, 0);
                            checks++;
                        }
                    }
                }

                Assert.True(checks > 200);
                Pixel(pixels, dpi, 210, 20, 0, 0, 0);
                using var second = MapSpriteCatalogUse.AcquireUnqualified([owner]);
                Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi, spriteCatalogUse: second));
            }
        }

        await map.DisposeAsync();
        Assert.Equal(0, map.PublishedTiles);
    }
}
