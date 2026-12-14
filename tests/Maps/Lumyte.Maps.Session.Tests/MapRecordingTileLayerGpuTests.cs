using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Text;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Lumyte.Maps.UI;
using Lumyte.Memory;
using Lumyte.Resources;
using Lumyte.UI;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Exercises maps through the per-element image contract with real tile workers.</summary>
public sealed partial class MapRecordingTests
{
    /// <summary>Two mounted maps can render independently and one can move while its old image is still borrowed.</summary>
    /// <returns>Checks per-host identity, transfer and release.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task TiledMapLayersSurviveHostTransferAsync()
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        await CheckTransferAsync(device);
    }

    /// <summary>Exercises the same public tiled view on Vulkan.</summary>
    /// <returns>Completion of the host transfer.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task VulkanTiledMapLayersSurviveHostTransferAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckTransferAsync(device);
    }

    /// <summary>Exercises the same public tiled view on WebGPU.</summary>
    /// <returns>Completion of the host transfer.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task WgpuTiledMapLayersSurviveHostTransferAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckTransferAsync(device);
    }

    /// <summary>Composites labels without changing the previously published geometry texture.</summary>
    /// <returns>Checks GPU composition and retirement on Direct3D 12.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task TileViewportCompositesDirect3D12Async()
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        await CheckCompositeAsync(device);
    }

    /// <summary>Checks single-image label composition on Vulkan.</summary>
    /// <returns>The composite tile check.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task TileViewportCompositesVulkanAsync()
    {
        using var device = VulkanDevice.Create();
        await CheckCompositeAsync(device);
    }

    /// <summary>Checks single-image label composition on WebGPU.</summary>
    /// <returns>The composite tile check.</returns>
    [MapGpuFact]
    [Trait("Execution", "Gpu")]
    public async Task TileViewportCompositesWgpuAsync()
    {
        using var device = WgpuDevice.Create();
        await CheckCompositeAsync(device);
    }

    private static async Task CheckCompositeAsync(IGraphicDevice device)
    {
        var path = new PathBuilder2D();
        path.MoveTo(Vector2.Zero);
        path.LineTo(new(8, 0));
        path.LineTo(new(8, 8));
        path.Close();
        var outline = new TextGeometry2D(path.Build(), PaintGraph2D.Solid(new(1, 1, 1, 1)));
        var source = new MapTileLabelSource((_, name) => TextLayout2D.FromDrawings(name, new(0, 0, 8, 8), new(0, 0, 8, 8), 1, [outline]));
        var style = new MapStyle("recording", "composite", new(0, 0, 0, 1), [new("water", new(0, 0, 1, 1)), MapStyleLayer.Labels("poi", MapLabelStyle.ForTile(source))]);
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("map-composite", new Source(), [new Stage(false)], memory, new Runtime());
        await using var map = new MapSession(manager, new Tiles(0), style, new() { SelectVisibleTiles = true }, [new(0, 0, 0)]);
        DrawingPipelineBuilder2D pipeline = new DrawingPipelineBuilder2D().CacheComponentSelection().Use(DrawingPipelineComponents2D.GpuScanline).UsePreparedContent();
        await using var renderer = new DrawingTileRasterizer2D(device, pipeline, 768L * 1024 * 1024);
        await using var text = new TextDrawingContext2D(device);
        await using MapTileViewport viewport = map.CreateTileViewport(text, renderer, new() { CompositeInitialLabels = true });
        map.SetViewport(new(128, 128));
        MapTileFrame preview = await PumpTilesAsync(map, viewport, frame => frame.IsPreview && frame.ReadyCount == 1);
        IGraphicsTexture original = Assert.Single(preview.Images.ToArray()).Image;
        MapTileFrame ready = await PumpTilesAsync(map, viewport);
        Assert.Equal(1, ready.CompositedCount);
        Assert.Equal(0, ready.ReusedGeometryCount);
        Assert.Equal(2, ready.Labels);
        Assert.Equal(1, ready.RetainedCount);
        Assert.Equal(512L * 512 * 4, ready.ImageBytes);
        Assert.NotSame(original, Assert.Single(ready.Images.ToArray()).Image);
        Assert.Equal((512u, 512u), original.GetMipSize(0));
        viewport.ReleaseRetired();
        Assert.Throws<ObjectDisposedException>(() => original.GetMipSize(0));
    }

    private static async Task CheckTransferAsync(IGraphicDevice device)
    {
        await using var memory = new MemoryManager();
        await using var manager = new ResourceManager("map-host-transfer", new Source(), [new Stage(false)], memory, new Runtime());
        await using MapSession first = CreateMap();
        await using MapSession second = CreateMap();
        using var surface = new UiSurface(Compose.Panel()[Tiled(first), Tiled(second)]);
        surface.SetViewport(new(128, 64));
        surface.UpdateLayout();
        IUiImageLayerSource a = Assert.IsAssignableFrom<IUiImageLayerSource>(surface.RootElement.Children[0]);
        IUiImageLayerSource b = Assert.IsAssignableFrom<IUiImageLayerSource>(surface.RootElement.Children[1]);
        object? previous = b.ImageLayerKey;
        Assert.NotSame(a.ImageLayerKey, previous);
        using IUiImageLayer left = a.CreateImageLayer(device);
        using IUiImageLayer right = b.CreateImageLayer(device);
        using UiImageLayerFrame firstFrame = await ReadAsync(first, left);
        using UiImageLayerFrame oldFrame = await ReadAsync(second, right);
        IGraphicsTexture oldImage = Assert.Single(oldFrame.Images.ToArray()).Image;
        Assert.NotSame(Assert.Single(firstFrame.Images.ToArray()).Image, oldImage);
        firstFrame.Complete(default);

        surface.Rebuild(Compose.Panel()[Tiled(first)]);
        surface.UpdateTree();
        using var other = new UiSurface(Tiled(second));
        other.SetViewport(new(96, 48));
        other.UpdateLayout();
        IUiImageLayerSource moved = Assert.IsAssignableFrom<IUiImageLayerSource>(other.RootElement);
        Assert.NotSame(previous, moved.ImageLayerKey);
        using IUiImageLayer replacement = moved.CreateImageLayer(device);
        using UiImageLayerFrame current = await ReadAsync(second, replacement);
        Assert.NotSame(oldImage, Assert.Single(current.Images.ToArray()).Image);
        Assert.Equal((512u, 512u), oldImage.GetMipSize(0));
        oldFrame.Complete(default);
        current.Complete(default);
        using UiImageLayerFrame resumed = await ReadAsync(first, left);
        resumed.Complete(default);

        MapSession CreateMap()
        {
            var map = new MapSession(manager, new Tiles(1), Style(false), new() { SelectVisibleTiles = true }, [new(1, 0, 0)]);
            map.SetCamera(new(-90, 66.51326044311186, 1));
            return map;
        }

        static MapView Tiled(MapSession map) => new() { Session = map, Rendering = MapRenderingMode.Tiled, ClipToBounds = true };

        static async Task<UiImageLayerFrame> ReadAsync(MapSession map, IUiImageLayer layer)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            while (true)
            {
                map.Advance();
                UiImageLayerFrame? frame = layer.Acquire(Matrix3x2.Identity);
                Assert.NotNull(frame);
                layer.OnSubmitted();
                if (!frame.Images.IsEmpty)
                {
                    return frame;
                }

                frame.Complete(default);
                frame.Dispose();
                await Task.Delay(1, timeout.Token);
            }
        }
    }
}
