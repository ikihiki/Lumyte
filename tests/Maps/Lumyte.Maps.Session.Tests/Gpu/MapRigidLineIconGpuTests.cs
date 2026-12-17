using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Rigid line icons preserve borrowed color/SDF source sampling and native vector transforms.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Vectors, color sprites and explicit SDF sprites follow tangent/viewport rotation and local offset.</summary>
    /// <returns>Seventy-two native readbacks with completed atlas consumption and retained equivalence.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task RigidLineIconPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        await using MapSpriteAtlasOwner colorOwner = await PrepareMixedAtlasAsync(device, false);
        await using MapSpriteAtlasOwner fieldOwner = await PrepareMixedAtlasAsync(device, true);
        foreach (int kind in new[] { 0, 1, 2 })
        {
            foreach (string alignment in new[] { "map", "viewport" })
            {
                foreach (int zoom in new[] { 0, 1 })
                {
                    MapSpriteAtlasOwner owner = kind == 1 ? colorOwner : fieldOwner;
                    using MapSpriteAtlasUse? snapshot = kind == 0 ? null : owner.BeginUse();
                    string json = "{\"version\":8,\"sources\":{\"osm\":{\"type\":\"vector\"}},\"layers\":[{\"id\":\"icons\",\"type\":\"symbol\",\"source\":\"osm\",\"source-layer\":\"poi\",\"layout\":{\"symbol-placement\":\"line-center\",\"icon-image\":\"" + (kind == 0 ? "marker" : kind == 1 ? "icon" : "mask") + "\",\"icon-rotation-alignment\":\"" + alignment + "\",\"icon-size\":" + (kind == 0 ? 1 : 4) + ",\"icon-offset\":[" + (kind == 0 ? 0 : 4) + ",0],\"icon-rotate\":[\"step\",[\"zoom\"],0,1,90]},\"paint\":{\"icon-color\":\"#00ff00\",\"icon-opacity\":" + (kind == 2 ? "0.5" : "1") + "}}]}";
                    if (kind == 1)
                    {
                        json = json.Replace("\"icon-color\":\"#00ff00\",", string.Empty, StringComparison.Ordinal);
                    }

                    MapStyle imported = kind == 0
                        ? MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm", new Dictionary<string, TextLayout2D> { ["marker"] = RectangleLayout("marker", 1) })
                        : MapLibreStyle.ParseWithRasterIcons(json, "cartographic-gpu", "v1", "osm", snapshot!.Sprites);
                    await using var memory = new MemoryManager();
                    await using var manager = new ResourceManager("line-icon-gpu", new Source(), [new OrientationStage()], memory, new Runtime());
                    await using var map = new MapSession(manager, new CameraOverlapTiles(), new("cartographic-gpu", "v1", new(0, 0, 0, 1), imported.Layers), new(), [new(0, 0, 0)]);
                    map.SetViewport(new(512, 128));
                    map.SetCamera(new(0, 0, zoom));
                    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    while (map.PublishedTiles != 1)
                    {
                        map.Advance();
                        await Task.Delay(1, deadline.Token);
                    }

                    var canvas = new Canvas2D();
                    canvas.Begin();
                    map.Record(canvas);
                    DrawList2D recording = canvas.End();
                    foreach (float dpi in new[] { 1f, 1.5f, 2f })
                    {
                        using MapSpriteAtlasUse? consuming = kind == 0 ? null : owner.BeginUse();
                        var replay = new Canvas2D();
                        replay.Begin();
                        replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                        replay.Replay(recording);
                        byte[] pixels = await RenderAsync(device, replay.End(), null, dpi, spriteUse: consuming);
                        if (kind == 0)
                        {
                            bool horizontal = (alignment == "map") == (zoom == 1);
                            Pixel(pixels, dpi, 264, 64, 0, horizontal ? (byte)255 : (byte)0, 0);
                            Pixel(pixels, dpi, 256, 72, 0, horizontal ? (byte)0 : (byte)255, 0);
                        }
                        else
                        {
                            bool verticalOffset = (alignment == "map") != (zoom == 1);
                            int x = verticalOffset ? 256 : alignment == "map" ? 240 : 272;
                            int y = verticalOffset ? 80 : 64;
                            Pixel(pixels, dpi, x, y, kind == 1 ? (byte)188 : (byte)0, kind == 2 ? (byte)188 : (byte)0, 0);
                            Pixel(pixels, dpi, 256, 64, 0, 0, 0);
                        }

                        Pixel(pixels, dpi, 220, 10, 0, 0, 0);
                        using MapSpriteAtlasUse? retainedUse = kind == 0 ? null : owner.BeginUse();
                        using var retained = new DrawingScene2D();
                        DrawingNodeId2D node = retained.Insert(retained.Root, 0, recording);
                        retained.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                        using DrawingSceneReadLease2D borrow = retained.Borrow();
                        Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi, spriteUse: retainedUse));
                    }
                }
            }
        }
    }
}
