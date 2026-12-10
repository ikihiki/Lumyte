using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises revision-driven retained transfers with real registration generations and dependency metadata.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks Vulkan unchanged, local edit, reallocation, reset and image/sampler replacement pixels.</summary>
    /// <returns>The completed retained pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task VulkanRetainedTransferPixelsAsync()
    {
        using var raw = VulkanDevice.Create();
        using var device = new ValidationDevice(raw);
        await CheckRetainedTransferPixelsAsync(device);
        ArgumentTableBindingLimits admitted = device.Caps.ArgumentTableBindingLimits;
        var limited = new PartitionDevice(device, device.Caps with
        {
            MaxStorageBufferBindingSize = 256,
            ArgumentTableBindingLimits = admitted with { MaximumBufferRangeBytes = 256 },
        });
        await CheckRetainedTransferPixelsAsync(limited);
    }

    /// <summary>Checks Wgpu unchanged, local edit, reallocation, reset and image/sampler replacement pixels.</summary>
    /// <returns>The completed retained pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task WgpuRetainedTransferPixelsAsync()
    {
        using var raw = WgpuDevice.Create();
        using var device = new ValidationDevice(raw);
        await CheckRetainedTransferPixelsAsync(device);
        ArgumentTableBindingLimits admitted = device.Caps.ArgumentTableBindingLimits;
        var limited = new PartitionDevice(device, device.Caps with
        {
            MaxStorageBufferBindingSize = 256,
            ArgumentTableBindingLimits = admitted with { MaximumBufferRangeBytes = 256 },
        });
        await CheckRetainedTransferPixelsAsync(limited);
    }

    /// <summary>Checks a double-world scoped viewport and a stationary ordinary sibling on a second camera frame.</summary>
    /// <returns>The completed native readback check.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task VulkanScopedViewportPixelsAsync()
    {
        using var raw = VulkanDevice.Create();
        using var device = new ValidationDevice(raw);
        var description = new TextureDesc { Width = 64, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture texture = device.CreateTexture(description);
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = 2048, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using var resources = new DrawingPipelineResources2D(device);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using var scene = new DrawingScene2D();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(8, 0, 32, 4));
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 16, 4), new SRgba<float>(1, 0, 0, 1));
        DrawingNodeId2D node = viewport.Insert(0, canvas.End(), new(0, 0, 16, 4));
        viewport.SetWorldOffset(node, new(1e12 - 2, 1e12));
        scene.SetTransform(node, System.Numerics.Matrix3x2.CreateTranslation(2, 0));
        scene.SetTransform(viewport.Node, System.Numerics.Matrix3x2.CreateTranslation(3, 0));
        viewport.SetBounds(new(5, 0, 32, 4));
        canvas.Begin();
        canvas.FillRect(new(48, 0, 16, 4), new SRgba<float>(0, 0, 1, 1));
        scene.Insert(scene.Root, 1, canvas.End());
        var definition = new RetainedNativeDefinition(renderer, resources, readback);
        for (int frame = 0; frame < 4; frame++)
        {
            if (frame == 2)
            {
                var path = new PathBuilder2D();
                path.MoveTo(new(0, 0));
                path.LineTo(new(16, 0));
                path.LineTo(new(16, 4));
                path.LineTo(new(0, 4));
                path.Close();
                canvas.Begin();
                canvas.FillPath(path.Build(), new SRgba<float>(1, 0, 0, 1));
                viewport.ReplaceContent(node, canvas.End(), new(0, 0, 16, 4));
            }

            int cameraFrame = frame % 2;
            viewport.SetCamera(new(1e12 + (cameraFrame * 8), 1e12, cameraFrame + 1));
            using DrawingSceneReadLease2D lease = scene.Borrow();
            var target = new DrawingTarget2D { Description = description, Image = new(texture, frame == 0 ? TextureState.Undefined : TextureState.CopySource, frame == 0 ? default : new(PipelineStage.Copy, ResourceAccess.CopyRead)), LoadOp = AttachmentLoadOp.Clear };
            await session.ExecuteAsync(definition, (lease, target));
            await readback.MapAsync();
            try
            {
                byte[] pixels = new byte[2048];
                readback.CopyTo(pixels);
                for (int row = 0; row < 4; row++)
                {
                    for (int x = 0; x < 64; x++)
                    {
                        int offset = (row * 512) + (x * 8);
                        Assert.Equal(x >= 8 && x < 24 ? (ushort)0x3c00 : (ushort)0, BitConverter.ToUInt16(pixels, offset));
                        Assert.Equal(x >= 48 ? (ushort)0x3c00 : (ushort)0, BitConverter.ToUInt16(pixels, offset + 4));
                    }
                }
            }
            finally
            {
                readback.Unmap();
            }
        }
    }

    /// <summary>Fractional rotated viewport clipping agrees with the established frozen transformed-content path.</summary>
    /// <returns>The completed native oracle comparison.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task VulkanAffineScopedViewportMatchesFrozenOracleAsync()
    {
        using var raw = VulkanDevice.Create();
        using var device = new ValidationDevice(raw);
        var description = new TextureDesc { Width = 64, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture texture = device.CreateTexture(description);
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = 2048, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using var resources = new DrawingPipelineResources2D(device);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using DrawingRenderer2D oracleRenderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using var scene = new DrawingScene2D();
        DrawingViewport2D viewport = scene.AddViewport(scene.Root, 0, new(8.13f, 0.17f, 24.27f, 3.63f));
        scene.SetTransform(viewport.Node, System.Numerics.Matrix3x2.CreateRotation(0.07f) * System.Numerics.Matrix3x2.CreateScale(1.1f, 0.9f) * System.Numerics.Matrix3x2.CreateTranslation(1, 0));
        var canvas = new Canvas2D();
        canvas.Begin();
        var clip = new PathBuilder2D();
        clip.MoveTo(new(0, 0));
        clip.LineTo(new(20, 0));
        clip.LineTo(new(0, 4));
        clip.Close();
        Path2D triangle = clip.Build();
        canvas.ClipPath(triangle);
        canvas.FillRect(new(0, 0, 20, 4), new SRgba<float>(1, 0, 0, 1));
        DrawingNodeId2D node = viewport.Insert(0, canvas.End(), new(0, 0, 20, 4));
        scene.SetClip(node, triangle);
        var fixedClip = new PathBuilder2D();
        fixedClip.MoveTo(new(0, 0));
        fixedClip.LineTo(new(40, 0));
        fixedClip.LineTo(new(0, 3));
        fixedClip.Close();
        scene.SetClip(scene.Root, fixedClip.Build());
        viewport.SetWorldOffset(node, new(1e12, 1e12));
        var definition = new RetainedNativeDefinition(renderer, resources, readback);
        var oracleDefinition = new RetainedNativeDefinition(oracleRenderer, resources, readback);
        bool initialized = false;
        for (int frame = 0; frame < 5; frame++)
        {
            if (frame == 2)
            {
                viewport.SetCamera(new(0, 0, 1));
                viewport.SetWorldOffset(node, new(0, 0));
                scene.SetTransform(viewport.Node, System.Numerics.Matrix3x2.Identity);
                scene.SetClip(scene.Root, null);
                viewport.SetBounds(new(0, 0, 64, 4));
                var curveBuilder = new PathBuilder2D();
                curveBuilder.MoveTo(new(0, 0));
                curveBuilder.CubicTo(new(0, 1), new(1, 1), new(1, 0));
                curveBuilder.Close();
                Path2D curve = curveBuilder.Build();
                canvas.Begin();
                canvas.ClipPath(curve);
                canvas.FillPath(curve, new SRgba<float>(1, 0, 0, 1));
                viewport.ReplaceContent(node, canvas.End(), new(0, 0, 1, 1));
                scene.SetClip(node, curve);
            }

            viewport.SetCamera(frame < 2 ? new(1e12 + (frame * 5), 1e12, 1 + (frame * 0.4)) : new(frame == 4 ? 0.01 : 0, 0.5, frame == 2 ? 1 : 256));
            byte[] actual = await RenderAsync(scene, definition);
            using var oracle = new DrawingScene2D();
            using DrawingSnapshot2D snapshot = scene.CaptureSnapshot();
            int index = 0;
            foreach (DrawingSceneEntry2D entry in ((IDrawingSceneSource2D)snapshot).Entries)
            {
                if (entry.Visible)
                {
                    oracle.Insert(oracle.Root, index++, Renderer2D.TransformPages([entry.Content], entry.Transform, entry.Clips));
                }
            }

            byte[] expected = await RenderAsync(oracle, oracleDefinition);
            if (frame < 2)
            {
                Assert.Equal(expected, actual);
            }
            else
            {
                // Independently flattened curves can differ by one correlated 4x4 coverage sample.
                for (int offset = 0; offset < actual.Length; offset += 2)
                {
                    float difference = MathF.Abs((float)BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(actual, offset)) - (float)BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(expected, offset)));
                    Assert.InRange(difference, 0, 1f / 16);
                }
            }
        }

        async Task<byte[]> RenderAsync(DrawingScene2D source, RetainedNativeDefinition selected)
        {
            using DrawingSceneReadLease2D lease = source.Borrow();
            var target = new DrawingTarget2D { Description = description, Image = new(texture, initialized ? TextureState.CopySource : TextureState.Undefined, initialized ? new(PipelineStage.Copy, ResourceAccess.CopyRead) : default), LoadOp = AttachmentLoadOp.Clear };
            await session.ExecuteAsync(selected, (lease, target));
            initialized = true;
            await readback.MapAsync();
            try
            {
                byte[] result = new byte[2048];
                readback.CopyTo(result);
                return result;
            }
            finally
            {
                readback.Unmap();
            }
        }
    }

    private static async Task CheckRetainedTransferPixelsAsync(IGraphicDevice device)
    {
        var description = new TextureDesc { Width = 64, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture texture = device.CreateTexture(description);
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = 2048, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        var imageDescription = new TextureDesc { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination | TextureUsage.Sampled };
        using IGraphicsTexture red = device.CreateTexture(imageDescription);
        using IGraphicsTexture blue = device.CreateTexture(imageDescription);
        await UploadAsync(device, red, [255, 0, 0, 255]);
        await UploadAsync(device, blue, [0, 0, 255, 255]);
        using IGraphicsTextureView redView = red.CreateView();
        using IGraphicsTextureView blueView = blue.CreateView();
        using IGraphicsSampler nearest = device.CreateSampler(new() { MinFilter = FilterMode.Nearest, MagFilter = FilterMode.Nearest, MipmapFilter = FilterMode.Nearest });
        using IGraphicsSampler linear = device.CreateSampler(new() { MinFilter = FilterMode.Linear, MagFilter = FilterMode.Linear });
        using var resources = new DrawingPipelineResources2D(device);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using var scene = new DrawingScene2D();
        DrawingNodeId2D left = scene.Insert(scene.Root, 0, RetainedContent(false, 1, false));
        DrawingNodeId2D right = scene.Insert(scene.Root, 1, RetainedContent(false, 1, true));
        var definition = new RetainedNativeDefinition(renderer, resources, readback);
        var copyRead = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        for (int frame = 0; frame < 12; frame++)
        {
            if (frame == 2)
            {
                scene.ReplaceContent(left, RetainedContent(true, 1, false));
            }
            else if (frame == 3)
            {
                scene.ReplaceContent(left, RetainedContent(true, 64, false));
            }
            else if (frame == 5)
            {
                await session.ResetAsync();
            }
            else if (frame is 6 or 7 or 8)
            {
                var canvas = new Canvas2D();
                canvas.Begin();
                canvas.DrawImage(new(frame == 8 ? redView : blueView, frame == 6 ? nearest : linear), new(0, 0, 1, 1), new(0, 0, 32, 4));
                scene.ReplaceContent(left, canvas.End());
                if (frame == 6)
                {
                    var other = new Canvas2D();
                    other.Begin();
                    other.DrawImage(new(redView, linear), new(0, 0, 1, 1), new(32, 0, 32, 4));
                    scene.ReplaceContent(right, other.End());
                }
            }

            if (frame == 10)
            {
                scene.Remove(left);
            }

            using DrawingSceneReadLease2D lease = scene.Borrow();
            var target = new DrawingTarget2D { Description = description, Image = new(texture, frame == 0 ? TextureState.Undefined : TextureState.CopySource, frame == 0 ? default : copyRead), LoadOp = AttachmentLoadOp.Clear };
            try
            {
                await session.ExecuteAsync(definition, (lease, target));
            }
            catch (Exception error)
            {
                throw new InvalidOperationException($"Retained frame {frame} failed.", error);
            }

            await readback.MapAsync();
            try
            {
                byte[] pixels = new byte[2048];
                readback.CopyTo(pixels);
                for (int row = 0; row < 4; row++)
                {
                    for (int x = 0; x < 64; x++)
                    {
                        bool empty = frame >= 10 && x < 32;
                        bool isBlue = x < 32 && frame >= 2 && frame < 8;
                        int offset = (row * 512) + (x * 8);
                        Assert.Equal(isBlue || empty ? (ushort)0 : (ushort)0x3c00, BitConverter.ToUInt16(pixels, offset));
                        Assert.Equal((ushort)0, BitConverter.ToUInt16(pixels, offset + 2));
                        Assert.Equal(isBlue ? (ushort)0x3c00 : (ushort)0, BitConverter.ToUInt16(pixels, offset + 4));
                        Assert.Equal(empty ? (ushort)0 : (ushort)0x3c00, BitConverter.ToUInt16(pixels, offset + 6));
                    }
                }
            }
            finally
            {
                readback.Unmap();
            }
        }
    }

    private static DrawList2D RetainedContent(bool blue, int count, bool right)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        for (int index = 0; index < count; index++)
        {
            canvas.FillRect(new(right ? 32 : 0, 0, 32, 4), new SRgba<float>(blue ? 0 : 1, 0, blue ? 1 : 0, 1));
        }

        return canvas.End();
    }

    private sealed class RetainedNativeDefinition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources, IGraphicsBuffer<byte> readback) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
        {
            renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
            GraphicsPipelineTexture image = builder.GetOrImportTexture(input.Target.Image.Texture, input.Target.Image.InitialState, input.Target.Image.InitialScope);
            GraphicsPipelineBuffer<byte> output = builder.ImportBuffer(readback, input.Target.Image.InitialState == TextureState.Undefined ? default : new(PipelineStage.Host, ResourceAccess.HostRead));
            builder.AddPass("retained.readback", context => context.Commands.CopyTextureToBuffer(new() { Texture = context.GetTexture(image), Width = 64, Height = 4 }, new() { Buffer = context.GetBuffer(output).SliceElements(0, readback.Count), BytesPerRow = 512, RowsPerImage = 4 }))
                .UseTexture(image, TextureState.CopySource, new(PipelineStage.Copy, ResourceAccess.CopyRead))
                .UseBuffer(output, new(PipelineStage.Copy, ResourceAccess.CopyWrite));
            builder.ExportBuffer(output, new(PipelineStage.Host, ResourceAccess.HostRead));
        }
    }
}
