using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Direct3D12;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.Validation;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Checks active image-reference ranges against real Direct3D12 storage and validation.</summary>
public sealed partial class SceneRasterizationGpuTests
{
    /// <summary>Shrink and regrowth ignore stale tail references while preserving image pixels.</summary>
    /// <returns>The completed GPU and validation assertions.</returns>
    [Trait("GpuBackend", "Direct3D12")]
    [MapGpuFact(requiresDirect3D12: true)]
    [Trait("Execution", "Gpu")]
    public async Task ReferenceBufferCapacityPreservesActiveImageRangeAsync()
    {
        using var raw = Direct3D12Device.Create(new() { EnableDebugLayer = true });
        using var device = new ValidationDevice(raw);
        using IGraphicsTexture image = device.CreateTexture(new() { Width = 1, Height = 1, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled | TextureUsage.CopyDestination });
        uint pitch = device.GetTextureCopyLayout(TextureFormat.Rgba8Unorm).BytesPerRowAlignment;
        using (IGraphicsBuffer<byte> upload = device.CreateBuffer<byte>(new() { Count = pitch, Memory = MemoryPreference.Upload, Usage = BufferUsage.CopySource }))
        {
            await upload.MapAsync();
            byte[] pixels = new byte[pitch];
            Array.Fill(pixels, (byte)255);
            upload.CopyFrom(pixels);
            upload.Unmap();
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            commands.Barrier(new TextureBarrierDesc { Texture = image, Range = new(0, 1, 0, 1), BeforeState = TextureState.Undefined, AfterState = TextureState.CopyDestination, Before = default, After = new(PipelineStage.Copy, ResourceAccess.CopyWrite) });
            commands.Barrier(new BufferBarrierDesc<byte> { Buffer = upload.SliceElements(0, pitch), Before = new(PipelineStage.Host, ResourceAccess.HostWrite), After = new(PipelineStage.Copy, ResourceAccess.CopyRead) });
            commands.CopyBufferToTexture(new() { Buffer = upload.SliceElements(0, pitch), BytesPerRow = pitch, RowsPerImage = 1 }, new() { Texture = image, Width = 1, Height = 1 });
            commands.Barrier(new TextureBarrierDesc { Texture = image, Range = new(0, 1, 0, 1), BeforeState = TextureState.CopyDestination, AfterState = TextureState.Sampled, Before = new(PipelineStage.Copy, ResourceAccess.CopyWrite), After = new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead) });
            commands.Finish();
            using IGraphicsSubmission submission = device.Queue.Submit([commands]);
            await submission.WaitAsync();
        }

        using IGraphicsTextureView view = image.CreateView();
        TextureDesc description = new() { Width = 24, Height = 4, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource };
        using IGraphicsTexture target = device.CreateTexture(description);
        using var resources = new DrawingPipelineResources2D(device);
        await using var session = new GraphicsPipelineSession(device, new GraphicsSessionLayoutBuilder().Build(), new());
        using DrawingRenderer2D renderer = new DrawingPipelineBuilder2D().Build(session);
        using var scene = new DrawingScene2D();
        DrawingNodeId2D node = scene.Insert(scene.Root, 0, new DrawList2D([]));
        bool initialized = false;
        foreach (int count in new[] { 8, 3, 7, 10, 2, 10 })
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            for (int i = 0; i < count; i++)
            {
                canvas.FillRect(new(i * 2, 0, 2, 4), PaintGraph2D.ImagePattern(new() { View = view, Source = new(0, 0, 1, 1), PatternToLocal = System.Numerics.Matrix3x2.CreateScale(2, 4) * System.Numerics.Matrix3x2.CreateTranslation(i * 2, 0) }));
            }

            scene.ReplaceContent(node, canvas.End());
            using (DrawingSceneReadLease2D read = scene.Borrow())
            {
                await session.ExecuteAsync(new Definition(renderer, resources), (read, new DrawingTarget2D { Description = description, Image = new(target, initialized ? TextureState.CopySource : TextureState.Undefined, initialized ? new(PipelineStage.Copy, ResourceAccess.CopyRead) : default), LoadOp = AttachmentLoadOp.Clear }));
            }

            initialized = true;
            byte[] result = await PixelsAsync(device, target);
            for (int x = 0; x < 24; x++)
            {
                Assert.Equal(x < count * 2 ? 255 : 0, result[x * 4]);
            }
        }
    }
}
