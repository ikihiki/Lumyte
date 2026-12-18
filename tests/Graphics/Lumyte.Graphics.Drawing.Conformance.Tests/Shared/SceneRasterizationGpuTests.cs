using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks raster component exchange without changing scene, camera or session inputs.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    private static async Task<byte[]> RenderAsync(IGraphicDevice device, GraphicsPipelineSession session, DrawingRenderer2D renderer, DrawingPipelineResources2D resources, DrawingScene2D scene, IGraphicsTexture texture, TextureDesc description)
    {
        using (DrawingSceneReadLease2D read = scene.Borrow())
        {
            var target = new DrawingTarget2D { Description = description, Image = new(texture, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Clear };
            await session.ExecuteAsync(new Definition(renderer, resources), (read, target));
        }

        byte[] pixels = await PixelsAsync(device, texture);
        return pixels;
    }

    private static async Task<byte[]> PixelsAsync(IGraphicDevice device, IGraphicsTexture texture, TextureState initial = TextureState.ColorAttachment)
    {
        uint width = texture.Width;
        uint height = texture.Height;
        uint alignment = device.GetTextureCopyLayout(texture.Format).BytesPerRowAlignment;
        uint pitch = (((width * 4) + alignment - 1) / alignment) * alignment;
        using IGraphicsBuffer<byte> readback = device.CreateBuffer<byte>(new() { Count = pitch * height, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback });
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        commands.Barrier(new TextureBarrierDesc { Texture = texture, Range = new(0, 1, 0, 1), BeforeState = initial, AfterState = TextureState.CopySource, Before = initial == TextureState.Sampled ? new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead) : new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
        commands.CopyTextureToBuffer(new() { Texture = texture, Width = width, Height = height }, new() { Buffer = readback.SliceElements(0, readback.Count), BytesPerRow = pitch, RowsPerImage = height });
        commands.Barrier(new BufferBarrierDesc<byte> { Buffer = readback.SliceElements(0, readback.Count), Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.Host, ResourceAccess.HostRead) });
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        await readback.MapAsync();
        byte[] padded = new byte[readback.Count];
        readback.CopyTo(padded);
        readback.Unmap();
        byte[] pixels = new byte[width * height * 4];
        for (int row = 0; row < height; row++)
        {
            padded.AsSpan((int)(row * pitch), (int)(width * 4)).CopyTo(pixels.AsSpan((int)(row * width * 4)));
        }

        return pixels;
    }

    private sealed class Definition(DrawingRenderer2D renderer, DrawingPipelineResources2D resources) : IGraphicsPipelineDefinition<(DrawingSceneReadLease2D Scene, DrawingTarget2D Target)>
    {
        public void AppendTo(GraphicsPipelineBuilder builder, (DrawingSceneReadLease2D Scene, DrawingTarget2D Target) input, CancellationToken cancellationToken = default)
            => renderer.AppendTo(builder, input.Scene, input.Target, resources, cancellationToken);
    }
}
