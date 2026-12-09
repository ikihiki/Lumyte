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
        var definition = new RetainedNativeDefinition(renderer, resources);
        var copyRead = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        var copyWrite = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
        var host = new BarrierScope(PipelineStage.Host, ResourceAccess.HostRead);
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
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
            using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
            {
                try
                {
                    await session.RecordAsync(definition, (lease, target), commands);
                }
                catch (Exception error)
                {
                    throw new InvalidOperationException($"Retained frame {frame} failed.", error);
                }

                commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = color, After = copyRead });
                commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = frame == 0 ? default : host, After = copyWrite });
                commands.CopyTextureToBuffer(new() { Texture = texture, Width = 64, Height = 4 }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = 512, RowsPerImage = 4 });
                commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = copyWrite, After = host });
                commands.Finish();
                using IGraphicsSubmission submission = device.Queue.Submit([commands]);
                await submission.WaitAsync();
                renderer.CompleteRetained(commands);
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

    private sealed class RetainedNativeDefinition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
            => renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
    }
}
