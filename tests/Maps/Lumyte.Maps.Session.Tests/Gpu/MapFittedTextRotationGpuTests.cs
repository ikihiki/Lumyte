using System.Numerics;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Text rotation is independent of the unrotated layout bounds used to fit an icon.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Visible rotated text keeps fitted icon dimensions, pixels and retained replay unchanged.</summary>
    /// <returns>Actual vector pair readbacks at three DPI scales for literal and feature rotation.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task FittedTextRotationPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        foreach (int iconRotation in new[] { 0, 90 })
        {
            foreach (float dpi in new[] { 1f, 1.5f, 2f })
            {
                foreach (int rotation in new[] { 0, 90 })
                {
                    string angle = rotation == 0 ? "0" : """["case",["has","name"],90,0]""";
                    string json = """{"version":8,"sources":{"osm":{"type":"vector"}},"layers":[{"id":"fit","type":"symbol","source":"osm","source-layer":"poi","layout":{"icon-image":"panel","icon-rotate":ICONANGLE,"icon-text-fit":"both","icon-text-fit-padding":[4,4,4,4],"text-font":["Test Font"],"text-field":"Point","text-rotate":ANGLE},"paint":{"icon-color":"blue","text-color":"white"}}]}""".Replace("ICONANGLE", iconRotation == 0 ? "0" : """["step",["zoom"],90,1,0]""", StringComparison.Ordinal).Replace("ANGLE", angle, StringComparison.Ordinal);
                    var texts = new Dictionary<string, MapLibreTextCatalog> { ["fit"] = new(new Dictionary<string, TextLayout2D> { ["Point"] = RectangleLayout("Point", 1) }, ["Test Font"]) };
                    MapStyle imported = MapLibreStyle.Parse(json, "cartographic-gpu", "v1", "osm", new Dictionary<string, TextLayout2D> { ["panel"] = RectangleLayout("panel", 1) }, texts);
                    var style = new MapStyle(imported.SchemaId, "v1", new(0, 0, 0, 1), imported.Layers);
                    await using var memory = new MemoryManager();
                    await using var manager = new ResourceManager("fit-text-rotation-gpu", new Source(), [new CartographicStage()], memory, new Runtime());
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
                    DrawList2D draw = canvas.End();
                    var replay = new Canvas2D();
                    replay.Begin();
                    replay.ConcatTransform(Matrix3x2.CreateTranslation(0.25f, 0));
                    replay.Replay(draw);
                    byte[] pixels = await RenderAsync(device, replay.End(), null, dpi);
                    Pixel(pixels, dpi, 256, 64, 255, 255, 255);
                    Pixel(pixels, dpi, 248, 64, rotation == 0 ? (byte)255 : (byte)0, rotation == 0 ? (byte)255 : (byte)0, 255);
                    Pixel(pixels, dpi, 256, 56, rotation == 90 ? (byte)255 : (byte)0, rotation == 90 ? (byte)255 : (byte)0, 255);
                    Pixel(pixels, dpi, 240, 64, 0, 0, 0);
                    Pixel(pixels, dpi, 256, 80, 0, 0, 0);
                    Pixel(pixels, dpi, 244, 64, 0, 0, iconRotation == 0 ? (byte)255 : (byte)0);
                    Pixel(pixels, dpi, 256, 52, 0, 0, iconRotation == 90 ? (byte)255 : (byte)0);
                    using var scene = new DrawingScene2D();
                    DrawingNodeId2D node = scene.Insert(scene.Root, 0, draw);
                    scene.SetTransform(node, Matrix3x2.CreateTranslation(0.25f, 0));
                    using DrawingSceneReadLease2D borrow = scene.Borrow();
                    Assert.Equal(pixels, await RenderAsync(device, null, borrow, dpi));
                }
            }
        }
    }
}
