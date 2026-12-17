using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Vulkan;
using Lumyte.Maps.UI;
using Lumyte.Mathematics.Colors;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.UI;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Analytic hardware pixels for tile ownership, host DPI, UI parent bounds and overlay order.</summary>
public sealed partial class MapVisualTests
{
    /// <summary>Executes both host DPI scales against independent known interior and seam colors.</summary>
    /// <returns>The actual GPU readback checks.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task AdjacentExtentsTransparencyDpiParentClipAndOverlayAsync()
    {
        using var device = VulkanDevice.Create();
        foreach ((float Dpi, double Longitude) scenario in new[] { (1f, 0.0), (2f, 0.0), (1.5f, 0.0), (1f, 0.17578125), (2f, 0.17578125), (1.5f, 0.17578125) })
        {
            float dpi = scenario.Dpi;
            await using var memory = new MemoryManager();
            await using var manager = new ResourceManager("visual-map", new Source(), [new Stage()], memory, new Runtime());
            var style = new MapStyle("visual", "v1", new(0, 0, 0, 1), [
                new("water", new(0, 0, 1, 0.5f)),
                new("roads", new(1, 0, 0, 1), new StrokeStyle2D { Width = 8, Cap = LineCap2D.Round }),
                new("roads", new(1, 1, 1, 1), new StrokeStyle2D { Width = 4, Cap = LineCap2D.Round }),
            ]);
            await using var map = new MapSession(manager, new Tiles(), style, new(), [new(1, 0, 0), new(1, 1, 0)]);
            map.SetCamera(new(scenario.Longitude, 66.51326044311186, 1));
            CoreCompose.Definitions.Panel panel = CoreCompose.Panel(width: 384, height: 128, clipToBounds: true)[
                new MapView { Session = map },
                CoreCompose.Rectangle(width: 16, height: 16, fill: new SRgba<float>(0, 1, 0, 1)),
                new OverflowWidget()];
            using var surface = new UiSurface(CoreCompose.Panel()[panel]);
            surface.SetViewport(new(512, 128));
            var initial = new Canvas2D();
            initial.Begin();
            surface.Record(initial);
            _ = initial.End();
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (map.PublishedTiles != 2)
            {
                map.Advance();
                await Task.Delay(1, deadline.Token);
            }

            var canvas = new Canvas2D();
            canvas.Begin();
            surface.Record(canvas);
            DrawList2D direct = canvas.End();
            using UiDrawingScene2D scene = surface.CreateDrawingScene();
            scene.Update();
            scene.Update();
            Assert.Equal(0, scene.LastRecordingCount);
            using DrawingSceneReadLease2D borrow = scene.Borrow();
            byte[] first = await RenderAsync(device, direct, null, dpi);
            byte[] retained = await RenderAsync(device, null, borrow, dpi);
            await File.WriteAllBytesAsync($"/tmp/lumyte-map-dpi-{dpi}-{scenario.Longitude}.rgba", first);
            Assert.Equal(first, retained);
            Pixel(first, dpi, 8, 8, 0, 255, 0);
            Pixel(first, dpi, 400, 40, 255, 0, 255);
            Pixel(first, dpi, 380, 115, 255, 255, 0);
            Pixel(first, dpi, 400, 115, 255, 0, 255);
            Pixel(first, dpi, 100, 32, 0, 0, 188);
            Pixel(first, dpi, 191, 32, 0, 0, 188);
            Pixel(first, dpi, 192, 32, 0, 0, 188);
            Pixel(first, dpi, 193, 32, 0, 0, 188);
            Pixel(first, dpi, 191, 64, 255, 255, 255);
            Pixel(first, dpi, 192, 64, 255, 255, 255);
            Pixel(first, dpi, 193, 64, 255, 255, 255);
            Pixel(first, dpi, 192, 67, 255, 0, 0);
        }
    }

    /// <summary>A fractional source-tile scale must not double-own the pixel centered on a shared edge.</summary>
    /// <returns>The independent analytic seam oracle.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task FractionalZoomSharedEdgeOwnsEachPixelOnceAsync()
    {
        using var device = VulkanDevice.Create();
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("fractional-seam", new Source(), [new Stage()], memory, new Runtime());
        var style = new MapStyle("visual", "v1", new(0, 0, 0, 1), [new("water", new(0, 0, 1, 0.5f))]);
        await using var map = new MapSession(manager, new Tiles(), style, new(), [new(1, 0, 0), new(1, 1, 0)]);
        map.SetViewport(new(512, 128));
        map.SetCamera(new(-0.13321727635345296, 66.51326044311186, 1.4));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (map.PublishedTiles != 2)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }

        var canvas = new Canvas2D();
        canvas.Begin();
        map.Record(canvas);
        byte[] pixels = await RenderAsync(device, canvas.End(), null, 1);
        for (int x = 254; x <= 258; x++)
        {
            Pixel(pixels, 1, x, 32, 0, 0, 188);
        }
    }

    /// <summary>A deterministic public camera path preserves alpha ownership and direct/retained output.</summary>
    /// <returns>The hardware movement oracle.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task DeterministicPanZoomPathMatchesRetainedAnalyticWaterAsync()
    {
        using var device = VulkanDevice.Create();
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("movement", new Source(), [new Stage()], memory, new Runtime());
        var style = new MapStyle("visual", "v1", new(0, 0, 0, 1), [new("water", new(0, 0, 1, 0.5f))]);
        await using var map = new MapSession(manager, new Tiles(), style, new() { SelectVisibleTiles = true }, [new(1, 0, 0), new(1, 1, 0)]);
        map.SetCamera(new(0, 66.51326044311186, 1));
        using var surface = new UiSurface(new MapView { Session = map });
        surface.SetViewport(new(512, 128));
        surface.UpdateLayout();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (map.PublishedTiles != 2)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }

        using UiDrawingScene2D scene = surface.CreateDrawingScene();
        foreach (int step in Enumerable.Range(0, 4))
        {
            if (step == 1)
            {
                surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Down, new(100, 50)));
                surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Move, new(100.5f, 50)));
                surface.Dispatch(new UiPointerInput(1, UiPointerPhase.Up, new(100.5f, 50)));
            }
            else if (step == 2)
            {
                surface.Dispatch(new UiWheelInput(new(300, 32), new(0, -64)));
            }
            else if (step == 3)
            {
                map.Pan(new(-20, 3));
            }

            var canvas = new Canvas2D();
            canvas.Begin();
            surface.Record(canvas);
            byte[] direct = await RenderAsync(device, canvas.End(), null, 1);
            scene.Update();
            using DrawingSceneReadLease2D borrow = scene.Borrow();
            Assert.Equal(direct, await RenderAsync(device, null, borrow, 1));
            for (int x = 16; x < 496; x++)
            {
                Pixel(direct, 1, x, 32, 0, 0, 188);
            }
        }
    }

    /// <summary>Loaded children replace only their owned cells; translucent parent fallback never draws beneath them.</summary>
    /// <returns>The actual hardware fallback oracle.</returns>
    [Trait("Execution", "Gpu")]
    [Trait("GpuBackend", "Vulkan")]
    [MapGpuFact]
    public async Task SpatialParentFallbackPartitionsChildAlphaWithoutOverlapAsync()
    {
        using var device = VulkanDevice.Create();
        await using var memory = new MemoryManager();
        var stage = new FallbackStage();
        await using var manager = new ResourceManager("fallback", new Source(), [stage], memory, new Runtime());
        var style = new MapStyle("visual", "v1", new(0, 0, 0, 1), [new("water", new(0, 0, 1, 0.5f))]);
        await using var map = new MapSession(manager, new FallbackTiles(), style, new() { PrefetchRadius = 0, MaxPrefetchTiles = 0, MaxFallbackDepth = 1 });
        using var completeOnExit = new FallbackCompletion(stage);
        map.SetViewport(new(512, 128));
        map.SetCamera(new(-90, 66.51326044311186, 1));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (map.PublishedTiles != 1)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }

        using var surface = new UiSurface(new MapView { Session = map });
        surface.SetViewport(new(512, 128));
        surface.UpdateLayout();
        using UiDrawingScene2D scene = surface.CreateDrawingScene();
        map.SetCamera(new(-90, 66.51326044311186, 2));
        map.Advance();
        await CheckAsync();
        stage.Child.TrySetResult(stage.Content);
        while (map.PublishedTiles != 2)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }

        await CheckAsync();
        stage.All.TrySetResult(stage.Content);
        while (map.InFlightTiles != 0 || map.PublishedTiles < 5)
        {
            map.Advance();
            await Task.Delay(1, deadline.Token);
        }

        await CheckAsync();

        async Task CheckAsync()
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            surface.Record(canvas);
            byte[] pixels = await RenderAsync(device, canvas.End(), null, 1);
            scene.Update();
            using DrawingSceneReadLease2D borrow = scene.Borrow();
            Assert.Equal(pixels, await RenderAsync(device, null, borrow, 1));
            foreach (int x in new[] { 100, 255, 256, 257, 400 })
            {
                foreach (int y in new[] { 32, 63, 64, 65, 100 })
                {
                    Pixel(pixels, 1, x, y, 0, 0, 188);
                }
            }
        }
    }
}
