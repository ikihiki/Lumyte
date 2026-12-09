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

/// <summary>Verifies current-frame data through the public renderer/session API on native backends.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks repeated native Vulkan recording, submission, completion and analytic pixel readback.</summary>
    /// <returns>The completed pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task VulkanRendererPipelineSessionRebindsFramesAsync()
    {
        using var raw = VulkanDevice.Create();
        using var device = new ValidationDevice(raw);
        await CheckRendererPipelineSessionFramesAsync(device);
    }

    /// <summary>Checks repeated native Wgpu recording, submission, completion and analytic pixel readback.</summary>
    /// <returns>The completed pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task WgpuRendererPipelineSessionRebindsFramesAsync()
    {
        using var raw = WgpuDevice.Create();
        using var device = new ValidationDevice(raw);
        await CheckRendererPipelineSessionFramesAsync(device);
    }

    /// <summary>Checks a shared retained graph writes A's texture before B samples it, including changed input.</summary>
    /// <returns>The completed pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task VulkanDistinctRendererTextureCompositionAsync()
    {
        using var raw = VulkanDevice.Create();
        using var device = new ValidationDevice(raw);
        await CheckRendererPipelineSessionFramesAsync(device, true);
    }

    /// <summary>Checks texture-mediated distinct renderer composition through Wgpu validation.</summary>
    /// <returns>The completed pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task WgpuDistinctRendererTextureCompositionAsync()
    {
        using var raw = WgpuDevice.Create();
        using var device = new ValidationDevice(raw);
        await CheckRendererPipelineSessionFramesAsync(device, true);
    }

    private static async Task CheckRendererPipelineSessionFramesAsync(IGraphicDevice device, bool mixed = false)
    {
        var description = new TextureDesc { Width = 64, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture texture = device.CreateTexture(description);
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = 2048, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using var resources = new DrawingPipelineResources2D(device);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new StandardDrawingPipelineBuilder2D().Build(session);
        using DrawingRenderer2D second = new StandardDrawingPipelineBuilder2D().Build(session);
        var pair = new NativeRendererPair(renderer, second);
        TextureDesc intermediateDescription = description with { Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
        using IGraphicsTexture intermediate = device.CreateTexture(intermediateDescription);
        using IGraphicsTextureView view = intermediate.CreateView(new());
        using IGraphicsSampler sampler = device.CreateSampler(new());
        var copyRead = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        var copyWrite = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
        var host = new BarrierScope(PipelineStage.Host, ResourceAccess.HostRead);
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
        try
        {
            int[] counts = [1, 32, 2, 32, 1, 8];
            for (int frame = 0; frame < 6; frame++)
            {
                bool red = frame is 0 or 1 or 4;
                var canvas = new Canvas2D();
                canvas.Begin();
                int count = counts[frame];
                for (int index = 0; index < count; index++)
                {
                    canvas.FillRect(new(0, 0, 64, 4), new SRgba<float>(red ? 1 : 0, 0, red ? 0 : 1, 1));
                }

                var target = new DrawingTarget2D
                {
                    Image = new(texture, frame == 0 ? TextureState.Undefined : TextureState.CopySource, frame == 0 ? default : copyRead),
                    Description = description,
                    LoadOp = AttachmentLoadOp.Clear,
                };
                using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
                {
                    if (mixed)
                    {
                        var initial = new DrawingTextureInput2D(intermediate, frame == 0 ? TextureState.Undefined : TextureState.Sampled, frame == 0 ? default : new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead));
                        var sourceTarget = new DrawingTarget2D { Image = initial, Description = intermediateDescription, LoadOp = AttachmentLoadOp.Clear };
                        var consumer = new Canvas2D();
                        consumer.Begin();
                        consumer.DrawImage(new(view, sampler), new(0, 0, 64, 4), new(0, 0, 64, 4));
                        await session.RecordAsync(pair, (new DrawingRecording2D(canvas.End(), sourceTarget, resources), new DrawingRecording2D(consumer.End(), target, resources, imageInput: _ => initial)), commands);
                    }
                    else
                    {
                        await session.RecordAsync(renderer, new DrawingRecording2D(canvas.End(), target, resources), commands);
                    }

                    commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = color, After = copyRead });
                    commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = frame == 0 ? default : host, After = copyWrite });
                    commands.CopyTextureToBuffer(new() { Texture = texture, Width = 64, Height = 4 }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = 512, RowsPerImage = 4 });
                    commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = copyWrite, After = host });
                    commands.Finish();
                    try
                    {
                        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
                        await submission.WaitAsync();
                    }
                    catch (InvalidOperationException exception)
                    {
                        throw new InvalidOperationException($"Session frame {frame} failed validation.", exception);
                    }
                }

                await readback.MapAsync();
                try
                {
                    byte[] pixels = new byte[2048];
                    readback.CopyTo(pixels);
                    for (int index = 0; index < pixels.Length; index += 8)
                    {
                        ushort expectedRed = red ? (ushort)0x3c00 : (ushort)0;
                        ushort expectedBlue = red ? (ushort)0 : (ushort)0x3c00;
                        Assert.Equal(expectedRed, BitConverter.ToUInt16(pixels, index));
                        Assert.Equal((ushort)0, BitConverter.ToUInt16(pixels, index + 2));
                        Assert.Equal(expectedBlue, BitConverter.ToUInt16(pixels, index + 4));
                        Assert.Equal((ushort)0x3c00, BitConverter.ToUInt16(pixels, index + 6));
                    }
                }
                finally
                {
                    readback.Unmap();
                }
            }
        }
        finally
        {
            await session.DisposeAsync();
        }
    }

    private sealed class NativeRendererPair(DrawingRenderer2D first, DrawingRenderer2D second) : IGraphicsPipelineDefinition<(DrawingRecording2D First, DrawingRecording2D Second)>
    {
        public void AppendTo(GraphicsPipelineBuilder pipeline, (DrawingRecording2D First, DrawingRecording2D Second) input, CancellationToken cancellationToken = default)
        {
            first.AppendTo(pipeline, input.First, cancellationToken);
            second.AppendTo(pipeline, input.Second, cancellationToken);
        }
    }
}
