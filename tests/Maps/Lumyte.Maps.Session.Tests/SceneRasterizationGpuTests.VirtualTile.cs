using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Lumyte.Virtualization;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks whole-item rasterization and reuse by virtual lists.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Scrolling a list by one row draws just the incoming row. Returning borrows the original images.</summary>
    /// <returns>The Direct3D 12 readback and cache checks.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task VirtualListReusesLocalRowImagesAsync()
    {
        const int Width = 24;
        const int Height = 12;
        const int RowBytes = Width * Height * 4;
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        DrawingPipelineBuilder2D pipeline = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.GpuScanline);
        await using var rasterizer = new DrawingTileRasterizer2D(device, pipeline, 128L * 1024 * 1024);
        var layout = new VirtualListLayout<int>(1000, Height, Width, index => index);
        var ranges = VirtualScrollRanges.ForList(0, Height);
        await using var scroll = new VirtualScroll<int, DrawingScene2D, IGraphicsTexture>(
            new RowCommands(), new() { MaxEntries = 3 }, 1, 3, 3 * RowBytes, RenderRowAsync);
        using var compositor = new DrawingImageCompositor2D(device);
        var definition = new ImageBatchDefinition(compositor);
        var description = new TextureDesc { Width = Width, Height = 2 * Height, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture output = device.CreateTexture(description);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        bool initialized = false;

        IGraphicsTexture first = await DrawRowsAsync(0);
        Assert.Equal(2, scroll.Renders);
        await DrawRowsAsync(1);
        Assert.Equal(3, scroll.Renders);
        Assert.Same(first, await DrawRowsAsync(0));
        Assert.Equal(3, scroll.CommandBuilds);
        Assert.Equal(3, scroll.Renders);
        Assert.Equal(3 * RowBytes, scroll.ResultBytes);

        async ValueTask<(IGraphicsTexture Result, long Bytes)> RenderRowAsync(VirtualItem<int> item, DrawingScene2D scene, CancellationToken token)
        {
            (IGraphicsTexture image, int regions) = await rasterizer.RenderAsync(scene, Width, Height, TextureFormat.Rgba8Srgb, _ => Task.CompletedTask, token);
            Assert.Equal(1, regions);
            return (image, RowBytes);
        }

        async Task<IGraphicsTexture> DrawRowsAsync(int top)
        {
            int offset = top * Height;
            scroll.Update(ranges.CreateView(new(0, offset, Width, 2 * Height)), layout, layout.GetAddress);
            Assert.Equal(new[] { top, top + 1 }, scroll.Visible.Select(row => row.Item.Key));
            do
            {
                await scroll.AdvanceAsync(TimeSpan.FromMilliseconds(10), timeout.Token);
                foreach (VirtualScrollItem<int> row in scroll.Visible)
                {
                    Assert.Null(scroll.GetError(row.Item.Key));
                    Assert.NotEqual(VirtualItemState.BudgetLimited, scroll.GetState(row.Item.Key));
                }

                if (scroll.Visible.All(row => scroll.TryGetResult(row, out _)))
                {
                    break;
                }

                await Task.Delay(1, timeout.Token);
            }
            while (true);

            var images = new DrawingImagePlacement2D[2];
            for (int i = 0; i < images.Length; i++)
            {
                VirtualScrollItem<int> row = scroll.Visible[i];
                Assert.True(scroll.TryGetResult(row, out IGraphicsTexture? image));
                images[i] = new(image, new(0, (float)row.Item.Bounds.Y - offset, Width, Height), new(0, 0, Width, 2 * Height));
            }

            var target = new DrawingTarget2D
            {
                Description = description,
                Image = new(output, initialized ? TextureState.CopySource : TextureState.Undefined, initialized ? new(PipelineStage.Copy, ResourceAccess.CopyRead) : default),
                LoadOp = AttachmentLoadOp.Clear,
            };
            await session.ExecuteAsync(definition, (target, images));
            byte[] pixels = await PixelsAsync(device, output);
            initialized = true;
            byte[] expected = new byte[RowBytes * 2];
            for (int i = 0; i < expected.Length; i += 4)
            {
                expected[i + top + (i / RowBytes)] = 255;
                expected[i + 3] = 255;
            }

            Assert.Equal(expected, pixels);
            return images[0].Image;
        }
    }

    /// <summary>Cancellation between two submissions releases the partial output and permits a complete rerender.</summary>
    /// <returns>The Direct3D 12 cancellation and seam checks.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task VirtualTileRasterizerRecoversAfterFirstRegionAsync()
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        DrawingPipelineBuilder2D pipeline = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.GpuScanline);
        await using var rasterizer = new DrawingTileRasterizer2D(device, pipeline, 128L * 1024 * 1024);
        using var scene = new DrawingScene2D();
        var path = new PathBuilder2D();
        path.MoveTo(new(1, 1));
        for (int i = 1; i <= 25000; i++)
        {
            path.LineTo(new(1 + (318f * i / 25000), 1));
        }

        path.LineTo(new(319, 23));
        path.LineTo(new(1, 23));
        path.Close();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillPath(path.Build(), new SRgba<float>(0, 1, 0, 1));
        scene.Insert(scene.Root, 0, canvas.End());
        using var cancel = new CancellationTokenSource();
        int submissions = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rasterizer.RenderAsync(scene, 320, 24, TextureFormat.Rgba8Srgb, NextFrame, cancel.Token));
        Assert.Equal(2, submissions);

        (IGraphicsTexture image, int regions) = await rasterizer.RenderAsync(scene, 320, 24, TextureFormat.Rgba8Srgb, _ => Task.CompletedTask);
        using (image)
        {
            Assert.Equal(2, regions);
            byte[] pixels = await PixelsAsync(device, image, TextureState.Sampled);
            for (int x = 0; x < 320; x++)
            {
                int index = ((12 * 320) + x) * 4;
                byte expected = (byte)(x is 0 or 319 ? 0 : 255);
                Assert.True(expected == pixels[index + 1], $"Expected green {expected} at x={x}, got {pixels[index + 1]}.");
                Assert.Equal(expected, pixels[index + 3]);
            }
        }

        Task NextFrame(CancellationToken token)
        {
            if (++submissions == 2)
            {
                cancel.Cancel();
            }

            return Task.CompletedTask;
        }
    }

    private sealed class RowCommands : IVirtualContentSource<int, DrawingScene2D>
    {
        public long EstimateCpuBytes(VirtualItem<int> item) => 4096;

        public ValueTask<VirtualContent<DrawingScene2D>> PrepareAsync(VirtualItem<int> item, VirtualBuildContext context, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var canvas = new Canvas2D();
            canvas.Begin();
            var color = new SRgba<float>(item.Key == 0 ? 1 : 0, item.Key == 1 ? 1 : 0, item.Key == 2 ? 1 : 0, 1);
            canvas.FillRect(new(0, 0, (float)item.Bounds.Width, (float)item.Bounds.Height), color);
            DrawList2D commands = canvas.End();
            var scene = new DrawingScene2D();
            scene.Insert(scene.Root, 0, commands);
            return ValueTask.FromResult(new VirtualContent<DrawingScene2D>(scene, EstimateCpuBytes(item), scene));
        }
    }
}
