using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Validation;
using Lumyte.Graphics.Vulkan;
using Lumyte.Graphics.Wgpu;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks public drawing-to-effect-to-drawing with no native intermediate or view supplied by the caller.</summary>
public sealed partial class Drawing2DTests
{
    /// <summary>Checks Vulkan logical drawing and opacity through six changed premultiplied frames.</summary>
    /// <returns>The completed native pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task VulkanDrawingFacadePixelsAsync()
    {
        using var raw = VulkanDevice.Create();
        using var device = new ValidationDevice(raw);
        await CheckDrawingFacadePixelsAsync(device);
    }

    /// <summary>Checks Wgpu logical drawing and opacity through six changed premultiplied frames.</summary>
    /// <returns>The completed native pixel checks.</returns>
    [Trait("Execution", "Gpu")]
    [GpuFact]
    public async Task WgpuDrawingFacadePixelsAsync()
    {
        using var raw = WgpuDevice.Create();
        using var device = new ValidationDevice(raw);
        await CheckDrawingFacadePixelsAsync(device);
    }

    private static async Task CheckDrawingFacadePixelsAsync(IGraphicDevice device)
    {
        var description = new TextureDesc { Width = 64, Height = 4, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };
        TextureDesc external = description with { Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture texture = device.CreateTexture(external);
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = 2048, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using var resources = new DrawingPipelineResources2D(device);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D first = new StandardDrawingPipelineBuilder2D().Build(session);
        using DrawingRenderer2D second = new StandardDrawingPipelineBuilder2D().Build(session);
        var definition = new DrawingFacadeNative(first, second, description, resources);
        var copyRead = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyRead);
        var copyWrite = new BarrierScope(PipelineStage.Copy, ResourceAccess.CopyWrite);
        var host = new BarrierScope(PipelineStage.Host, ResourceAccess.HostRead);
        var color = new BarrierScope(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);
        for (int frame = 0; frame < 6; frame++)
        {
            bool red = frame < 2 || frame == 4;
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.FillRect(new(0, 0, 64, 4), new SRgba<float>(red ? 1 : 0, 0, red ? 0 : 1, 1));
            var target = new DrawingTarget2D { PixelOrigin = frame % 2 == 0 ? new(0, 0) : new(5, -3), Description = external, Image = new(texture, frame == 0 ? TextureState.Undefined : TextureState.CopySource, frame == 0 ? default : copyRead), LoadOp = AttachmentLoadOp.Clear };
            using (IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new()))
            {
                await session.RecordAsync(definition, (canvas.End(), target), commands);
                commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = TextureState.ColorAttachment, AfterState = TextureState.CopySource, Before = color, After = copyRead });
                commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = frame == 0 ? default : host, After = copyWrite });
                commands.CopyTextureToBuffer(new() { Texture = texture, Width = 64, Height = 4 }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = 512, RowsPerImage = 4 });
                commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = copyWrite, After = host });
                commands.Finish();
                using IGraphicsSubmission submission = device.Queue.Submit([commands]);
                await submission.WaitAsync();
            }

            await readback.MapAsync();
            try
            {
                byte[] pixels = new byte[2048];
                readback.CopyTo(pixels);
                for (int index = 0; index < pixels.Length; index += 8)
                {
                    Assert.Equal(red ? (ushort)0x3800 : (ushort)0, BitConverter.ToUInt16(pixels, index));
                    Assert.Equal((ushort)0, BitConverter.ToUInt16(pixels, index + 2));
                    Assert.Equal(red ? (ushort)0 : (ushort)0x3800, BitConverter.ToUInt16(pixels, index + 4));
                    Assert.Equal((ushort)0x3800, BitConverter.ToUInt16(pixels, index + 6));
                }
            }
            finally
            {
                readback.Unmap();
            }
        }

        // A's managed intermediate and its child views must release even while B remains live.
        first.Dispose();
        using IGraphicsCommandBuffer final = device.CreateCommandBuffer(new());
        var plain = new Canvas2D();
        plain.Begin();
        plain.FillRect(new(0, 0, 64, 4), new SRgba<float>(0, 1, 0, 1));
        await session.RecordAsync(second, new DrawingRecording2D(plain.End(), new() { Description = external, Image = new(texture, TextureState.CopySource, copyRead), LoadOp = AttachmentLoadOp.Clear }, resources), final);
        final.Dispose();
    }

    private sealed class DrawingFacadeNative(DrawingRenderer2D first, DrawingRenderer2D second, TextureDesc description, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawList2D Commands, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawList2D Commands, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
        {
            EffectImage source = builder.AppendDrawing(first, input.Commands, description, resources, cancellationToken: cancellationToken);
            source = source with { Bounds = source.Bounds.Offset((int)input.Target.PixelOrigin.X, (int)input.Target.PixelOrigin.Y) };
            EffectImage faded = builder.AppendOpacity(source, 0.5f);
            builder.AppendDrawing(second, faded, input.Target, resources, cancellationToken: cancellationToken);
        }
    }
}
