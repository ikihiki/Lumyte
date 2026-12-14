using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks compositing of completed virtual scroll images.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Overlapping and repeated texture placements must respect their own clips and painter order.</summary>
    /// <returns>The real-device readback comparison.</returns>
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task VirtualImagesPreserveRepeatedSourcesAndClipsAsync()
    {
        using var device = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        using var resources = new DrawingPipelineResources2D(device);
        TextureDesc tile = new() { Width = 16, Height = 16, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
        TextureDesc output = tile with { Width = 48, Height = 32, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture red = device.CreateTexture(tile);
        using IGraphicsTexture green = device.CreateTexture(tile);
        using IGraphicsTexture result = device.CreateTexture(output);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Use(DrawingPipelineComponents2D.GpuScanline).Build(session);
        using var compositor = new DrawingImageCompositor2D(device);
        using var scene = new DrawingScene2D();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 16, 16), new SRgba<float>(1, 0, 0, 1));
        scene.Insert(scene.Root, 0, canvas.End());
        canvas.Begin();
        canvas.FillRect(new(0, 0, 16, 16), new SRgba<float>(0, 1, 0, 1));
        scene.Insert(scene.Root, 1, canvas.End());
        using DrawingSceneReadLease2D lease = scene.Borrow();
        var definition = new SliceDefinition(renderer, resources);
        var source = new DrawingTarget2D { Description = tile, Image = new(red, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
        await session.ExecuteAsync(definition, (lease, source, 0..1));
        await session.ExecuteAsync(definition, (lease, source with { Image = new(green, TextureState.Undefined, default) }, 1..2));

        var target = new DrawingTarget2D { Description = output, Image = new(result, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear, ClearColor = new(0, 0, 1, 1) };
        DrawingImagePlacement2D[] images =
        [
            new(red, new(0, 0, 32, 32), new(3, 2, 15, 28)),
            new(green, new(15, 0, 20, 32), new(0, 6, 48, 20)),
            new(red, new(30, 0, 20, 32), new(30, 9, 14, 14)),
            new(green, new(48, 0, 20, 32), new(0, 0, 48, 32)),
        ];
        await session.ExecuteAsync(new ImageBatchDefinition(compositor), (target, images));
        byte[] actual = await PixelsAsync(device, result);
        byte[] expected = new byte[48 * 32 * 4];
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 48; x++)
            {
                int channel = (x >= 3 && x < 18 && y >= 2 && y < 30) ? 0 : 2;
                if (x >= 15 && x < 35 && y >= 6 && y < 26)
                {
                    channel = 1;
                }

                if (x >= 30 && x < 44 && y >= 9 && y < 23)
                {
                    channel = 0;
                }

                int offset = ((y * 48) + x) * 4;
                expected[offset + channel] = 255;
                expected[offset + 3] = 255;
            }
        }

        Assert.Equal(expected, actual);

        // Redraw over the previous result so an incorrectly skipped clear leaves visible stale pixels.
        var parent = new Rect2D(8.75f, 4.25f, 29.5f, 22.5f);
        target = target with { Image = new(result, TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead)) };
        await session.ExecuteAsync(new ParentClipDefinition(compositor, parent), (target, images));
        byte[] clipped = await PixelsAsync(device, result);
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 48; x++)
            {
                // Pixel centers inside the parent retain the child clips and original painter order.
                if (x >= 9 && x < 38 && y >= 4 && y < 27)
                {
                    continue;
                }

                int offset = ((y * 48) + x) * 4;
                expected[offset] = 0;
                expected[offset + 1] = 0;
                expected[offset + 2] = 255;
            }
        }

        Assert.Equal(expected, clipped);
    }

    private sealed class ParentClipDefinition(DrawingImageCompositor2D compositor, Rect2D parent) : IGraphicsPipelineDefinition<(DrawingTarget2D Target, DrawingImagePlacement2D[] Images)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingTarget2D Target, DrawingImagePlacement2D[] Images) input, CancellationToken cancellationToken = default)
        {
            // An empty parent still clears the target when requested and leaves loaded pixels untouched.
            compositor.AppendImages(builder, input.Target, input.Images, default);
            DrawingTarget2D overlay = input.Target with { LoadOp = AttachmentLoadOp.Load };
            compositor.AppendImages(builder, overlay, input.Images, parent);
            compositor.AppendImages(builder, overlay, input.Images, new(12, 6, 0, 20));
        }
    }

    private sealed class ImageBatchDefinition(DrawingImageCompositor2D compositor) : IGraphicsPipelineDefinition<(DrawingTarget2D Target, DrawingImagePlacement2D[] Images)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingTarget2D Target, DrawingImagePlacement2D[] Images) input, CancellationToken cancellationToken = default)
        {
            compositor.AppendImages(builder, input.Target, ReadOnlyMemory<DrawingImagePlacement2D>.Empty);
            compositor.AppendImages(builder, input.Target with { LoadOp = AttachmentLoadOp.Load }, input.Images);
        }
    }
}
