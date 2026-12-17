using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Mathematics.Colors;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Intrinsic fitted-slice rotation composes with parent transforms and independent paint offsets.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Rotated fitted sprite slices retain single ownership across borders, content and multiple stretches.</summary>
    /// <returns>Thirty-six readbacks with independent inverse-frame interior oracle and exact retained equality.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task RotatedFittedSlicePixelsAsync()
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
        foreach (bool content in new[] { false, true })
        {
            foreach (string angle in new[] { "[\"step\",[\"zoom\"],90,1,0]", "[\"case\",[\"has\",\"name\"],-37,0]", "213" })
            {
                string json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"panel","type":"symbol","source":"osm","source-layer":"poi","layout":{"icon-image":"panel","icon-rotate":ANGLE,"icon-offset":[3,-2],"icon-text-fit":"both","icon-text-fit-padding":[4,4,4,4],"text-font":["Test Font"],"text-field":"Point"},"paint":{"icon-opacity":0.5,"icon-translate":[7,-3],"text-translate":[-30,8],"text-opacity":0}}]}""";
                json = json.Replace("ANGLE", angle, StringComparison.Ordinal);
                MapLibreSpriteManifest profile = content ? MapLibreSpriteManifest.Parse("""{"panel":{"x":0,"y":0,"width":8,"height":8,"content":[2,2,6,6],"stretchX":[[1,2],[4,6]],"stretchY":[[1,2],[4,6]]}}""", 8, 8) : manifest;
                MapPreparedSprite original = setup.Sprites["panel"];
                var sprites = new Dictionary<string, MapPreparedSprite> { ["panel"] = new(original.Image, profile.Entries["panel"]) };
                var texts = new Dictionary<string, MapLibreTextCatalog> { ["panel"] = new(new Dictionary<string, TextLayout2D> { ["Point"] = RectangleLayout("Point", 1) }, ["Test Font"]) };
                MapStyle imported = MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", sprites, texts);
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
                foreach (bool shear in new[] { true })
                {
                    Matrix3x2 frame = Matrix3x2.CreateTranslation(-256, -64)
                        * (shear ? new Matrix3x2(1, 0.2f, 0.35f, 1, 0, 0) : Matrix3x2.CreateRotation(0.37f))
                        * Matrix3x2.CreateTranslation(256.25f, 64);
                    float degrees = angle == "213" ? 213 : angle.Contains("step", StringComparison.Ordinal) ? 90 : -37;
                    Matrix3x2 rotation = Matrix3x2.CreateTranslation(-263, -61) * Matrix3x2.CreateRotation(degrees * MathF.PI / 180) * Matrix3x2.CreateTranslation(263, 61);
                    Assert.True(Matrix3x2.Invert(rotation * frame, out Matrix3x2 inverse));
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
                        for (int y = 20; y < 108; y++)
                        {
                            for (int x = 210; x < 310; x++)
                            {
                                var local = Vector2.Transform(new(((int)(x * dpi) + 0.5f) / dpi, ((int)(y * dpi) + 0.5f) / dpi), inverse);
                                if (local.X > (content ? 240 : 254) && local.X < (content ? 280 : 278) && local.Y > (content ? 43 : 52) && local.Y < (content ? 68 : 66))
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
    }
}
