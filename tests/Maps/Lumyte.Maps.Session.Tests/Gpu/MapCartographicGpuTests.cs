using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Memory;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Independent interior pixel checks for newly added cartographic primitives.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Checks dash gaps, halo/fill ordering, collision rejection, hole-aware anchors and bent glyph positions.</summary>
    /// <returns>The completed actual Vulkan pixel assertions.</returns>
    [Trait("Execution", "Gpu")]
    [MapGpuFact]
    public async Task CartographicDashHaloCollisionAndCurvedGlyphPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        byte[] dashed = await RenderCaseAsync([new("roads", new(1, 1, 1, 1), new StrokeStyle2D { Width = 10 }, rule: new MapStyleRule([new("kind", "straight")]), dash: new MapDashStyle([16, 16]))]);
        Pixel(dashed, 1, 8, 64, 255, 255, 255);
        Pixel(dashed, 1, 24, 64, 0, 0, 0);
        Pixel(dashed, 1, 40, 64, 255, 255, 255);
        var pointLabels = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Point"] = RectangleLayout("Point", 1) }, avoidCollisions: true, haloWidth: 4, haloColor: new(1, 0, 0, 1));
        byte[] halo = await RenderCaseAsync([MapStyleLayer.Labels("poi", pointLabels)]);
        Pixel(halo, 1, 256, 68, 255, 255, 255);
        Pixel(halo, 1, 254, 68, 255, 0, 0);
        Pixel(halo, 1, 279, 68, 0, 0, 0);
        var area = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Area"] = RectangleLayout("Area", 1) }, placement: MapLabelPlacement.PolygonInterior);
        byte[] interior = await RenderCaseAsync([MapStyleLayer.Labels("parks", area)]);
        Pixel(interior, 1, 176, 64, 255, 255, 255);
        Pixel(interior, 1, 256, 64, 0, 0, 0);
        var curved = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Curve"] = RectangleLayout("Curve", 2) }, placement: MapLabelPlacement.AlongLine);
        byte[] bent = await RenderCaseAsync([MapStyleLayer.Labels("roads", curved)]);
        await File.WriteAllBytesAsync("/tmp/lumyte-carto-bent.rgba", bent);
        Pixel(bent, 1, 247, 51, 255, 255, 255);
        Pixel(bent, 1, 256, 51, 0, 0, 0);
        Pixel(bent, 1, 265, 51, 255, 255, 255);
        var verticalLabels = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Vertical"] = RectangleLayout("Vertical", 2) }, placement: MapLabelPlacement.AlongLine);
        byte[] vertical = await RenderCaseAsync([MapStyleLayer.Labels("roads", verticalLabels)]);
        Pixel(vertical, 1, 256, 52, 255, 255, 255);
        Pixel(vertical, 1, 256, 64, 0, 0, 0);
        Pixel(vertical, 1, 256, 76, 255, 255, 255);
        var arrowPath = new PathBuilder2D();
        arrowPath.MoveTo(new(0, 0));
        arrowPath.LineTo(new(20, 5));
        arrowPath.LineTo(new(0, 10));
        arrowPath.Close();
        var arrow = TextLayout2D.FromDrawings("Arrow", new(0, 0, 20, 10), new(0, 0, 20, 10), 1, [new TextGeometry2D(arrowPath.Build(), PaintGraph2D.Solid(new(1, 1, 1, 1)))]);
        var directional = new MapLabelStyle(new Dictionary<string, TextLayout2D> { ["Arrow"] = arrow }, placement: MapLabelPlacement.AlongLine, keepUpright: false);
        byte[] arrows = await RenderCaseAsync([MapStyleLayer.Labels("roads", directional)]);
        Pixel(arrows, 1, 252, 64, 255, 255, 255);
        Pixel(arrows, 1, 252, 60, 0, 0, 0);
        Pixel(arrows, 1, 264, 60, 255, 255, 255);

        async Task<byte[]> RenderCaseAsync(MapStyleLayer[] passes)
        {
            await using var memory = new MemoryManager();
            await using var manager = new ResourceManager("cartographic-gpu", new Source(), [new CartographicStage()], memory, new Runtime());
            await using var map = new MapSession(manager, new CartographicTiles(), new("cartographic-gpu", "v1", new(0, 0, 0, 1), passes), new(), [new(0, 0, 0)]);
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
            return await RenderAsync(device, canvas.End(), null, 1);
        }
    }

    /// <summary>Ink from an owner ending at viewport X=0 remains visible across that ownership edge.</summary>
    /// <returns>The completed Vulkan readback assertions.</returns>
    [Trait("Execution", "Gpu")]
    [MapGpuFact]
    public async Task OffscreenOwnerLabelPixelsAsync()
    {
        using var device = VulkanDevice.Create();
        await using LabelBoundaryScene scene = await LabelBoundaryScene.CreateAsync(2, new(1000, 512));
        byte[] pixels = await RenderAsync(device, scene.Record(), null, 1);
        Pixel(pixels, 1, 8, 68, 0, 0, 0);
        Pixel(pixels, 1, 24, 68, 255, 255, 255);
    }
}
