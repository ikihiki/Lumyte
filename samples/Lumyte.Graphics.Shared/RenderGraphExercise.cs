using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Lumyte.Graphics.RenderGraph;
using Graph = Lumyte.Graphics.RenderGraph.RenderGraphTemplateBuilder;

namespace Lumyte.Graphics.Samples;

/// <summary>Checks graph-generated dependencies with exact GPU readback on every backend.</summary>
public static class RenderGraphExercise
{
    private static readonly BarrierScope _copyRead = new(PipelineStage.Copy, ResourceAccess.CopyRead);
    private static readonly BarrierScope _copyWrite = new(PipelineStage.Copy, ResourceAccess.CopyWrite);
    private static readonly BarrierScope _hostRead = new(PipelineStage.Host, ResourceAccess.HostRead);

    /// <summary>Verifies temporary resources, partial writes, owned views, culling and final host synchronization.</summary>
    /// <param name="device">The common backend device.</param>
    /// <returns>The report after exact readback succeeds.</returns>
    public static async Task<string> RunAsync(IGraphicDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        await CheckBuffersAsync(device);
        await CheckTexturesAsync(device);
        await CheckTextureLayersAsync(device);
        return "Render graph checks passed: temporary buffers/textures, owned views, culling, automatic barriers and exact GPU readback.";
    }

    private static async Task CheckBuffersAsync(IGraphicDevice device)
    {
        uint[] expected = [11, 22, 33, 44, 55, 66, 77, 88];
        using IGraphicsBuffer<uint> upload = device.CreateBuffer<uint>(new() { Count = 8, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload });
        await upload.MapAsync();
        upload.CopyFrom(expected);
        upload.Unmap();
        var graph = new Graph();
        GraphicsTemplateBuffer<uint> source = graph.InputBuffer(new BufferDesc<uint> { Count = 8, Usage = BufferUsage.CopySource, Memory = MemoryPreference.Upload }, "upload");
        GraphicsTemplateBuffer<uint> temporary = graph.CreateBuffer<uint>(new() { Count = 8, Usage = BufferUsage.CopySource | BufferUsage.CopyDestination }, "temporary");
        GraphicsTemplateBuffer<uint> result = graph.CreateBuffer<uint>(new() { Count = 8, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback }, "readback");
        graph.AddPass("upload-first-half", context => context.Commands.CopyBuffer(context.GetBuffer(source).SliceElements(0, 4), context.GetBuffer(temporary).SliceElements(0, 4)))
            .UseBuffer(source, _copyRead).UseBuffer(temporary, _copyWrite);
        graph.AddPass("upload-second-half", context => context.Commands.CopyBuffer(context.GetBuffer(source).SliceElements(4, 4), context.GetBuffer(temporary).SliceElements(4, 4)))
            .UseBuffer(source, _copyRead).UseBuffer(temporary, _copyWrite);
        graph.AddPass("readback", context => context.Commands.CopyBuffer(context.GetBuffer(temporary).SliceElements(0, 8), context.GetBuffer(result).SliceElements(0, 8)))
            .UseBuffer(temporary, _copyRead).UseBuffer(result, _copyWrite);
        graph.ExportBuffer(result, _hostRead);
        var native = new GraphicsNativeResourceField<IGraphicsBuffer<uint>, IGraphicsBuffer<uint>>("upload", GraphicsResourceDescriptor.Buffer(source.Description), allocation => allocation, _ => new(TextureState.Undefined, new(PipelineStage.Host, ResourceAccess.HostWrite)));
        GraphicsResourceField<GraphicsResourceValue<IGraphicsBuffer<uint>>, IGraphicsBuffer<uint>> logical = graph.BufferField<GraphicsResourceValue<IGraphicsBuffer<uint>>, uint>(source, value => value);
        var inputContract = new GraphicsStageContract<IGraphicsBuffer<uint>, GraphicsResourceValue<IGraphicsBuffer<uint>>>(new([native]), new([logical]), [new(logical, GraphicsResourceSource.Field(native))], [], GraphicsStageEffects.None, inputProjection: projection => projection.Resource(native));
        using GraphicsPipelineTemplate<IGraphicsBuffer<uint>, RenderGraphOutput> template = graph.Compile(new GraphicsInputStage<IGraphicsBuffer<uint>, GraphicsResourceValue<IGraphicsBuffer<uint>>>(inputContract));
        using var execution = new GraphicsPipelineBuilder(device, "buffer-readback");
        GraphicsPipelineTemplateInstance instance = execution.Invoke(template, upload);
        using CompiledGraphicsPipeline plan = execution.Compile();
        Require(plan.PassNames.SequenceEqual(["upload-first-half", "upload-second-half", "readback"]), "A partial buffer producer was culled.");
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        plan.Record(commands);
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        IGraphicsBuffer<uint> readback = plan.GetBuffer(instance.Buffer(result));
        await readback.MapAsync();
        uint[] actual = new uint[8];
        readback.CopyTo(actual);
        readback.Unmap();
        Require(actual.AsSpan().SequenceEqual(expected), "Graph buffer readback lost values from a partial write.");
    }

    private static async Task CheckTextureLayersAsync(IGraphicDevice device)
    {
        TextureCopyLayout layout = device.GetTextureCopyLayout(TextureFormat.Rgba8Unorm);
        uint pitch = Math.Max(layout.BytesPerRowAlignment, 16);
        uint rows = 3;
        while (((ulong)rows * pitch) % layout.BufferOffsetAlignmentInBytes != 0)
        {
            rows++;
        }

        var graph = new Graph();
        GraphicsTemplateTexture color = graph.CreateTexture(new() { Width = 4, Height = 3, ArrayLayers = 2, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource }, "color-layers");
        GraphicsTemplateBuffer<byte> result = graph.CreateBuffer<byte>(new() { Count = pitch * rows * 2, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback }, "readback");
        for (uint layer = 0; layer < 2; layer++)
        {
            uint selectedLayer = layer;
            graph.AddPass($"clear-layer-{selectedLayer}", context =>
            {
                IGraphicsTextureView view = context.CreateTextureView(color, new() { BaseArrayLayer = selectedLayer, ArrayLayerCount = 1 });
                ClearColor clear = selectedLayer == 0 ? new(1, 0, 0, 1) : new(0, 1, 0, 1);
                IRenderEncoder render = context.Commands.BeginRenderPass(new()
                {
                    ColorAttachments = [new() { View = view, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = clear }],
                });
                render.End();
            }).UseTexture(color, new TextureViewDesc { BaseArrayLayer = selectedLayer, ArrayLayerCount = 1 }, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite));
        }

        graph.AddPass("readback", context => context.Commands.CopyTextureToBuffer(
            new() { Texture = context.GetTexture(color), Width = 4, Height = 3, ArrayLayerCount = 2 },
            new() { Buffer = context.GetBuffer(result).SliceElements(0, pitch * rows * 2), BytesPerRow = pitch, RowsPerImage = rows }))
            .UseTexture(color, TextureState.CopySource, _copyRead).UseBuffer(result, _copyWrite);
        graph.ExportBuffer(result, _hostRead);
        var cpu = new GraphicsShape<int>([]);
        var inputContract = new GraphicsStageContract<int, int>(cpu, cpu, [], [], GraphicsStageEffects.None, inputProjection: _ => 0);
        using GraphicsPipelineTemplate<int, RenderGraphOutput> template = graph.Compile(new GraphicsInputStage<int, int>(inputContract));
        using var execution = new GraphicsPipelineBuilder(device, "texture-readback");
        GraphicsPipelineTemplateInstance instance = execution.Invoke(template, 0);
        using CompiledGraphicsPipeline plan = execution.Compile();
        Require(plan.PassNames.SequenceEqual(["clear-layer-0", "clear-layer-1", "readback"]), "A texture layer producer was culled.");
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        plan.Record(commands);
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        IGraphicsBuffer<byte> readback = plan.GetBuffer(instance.Buffer(result));
        await readback.MapAsync();
        byte[] actual = new byte[checked((int)readback.Count)];
        readback.CopyTo(actual);
        readback.Unmap();
        for (uint layer = 0; layer < 2; layer++)
        {
            byte[] pixel = layer == 0 ? [255, 0, 0, 255] : [0, 255, 0, 255];
            for (uint y = 0; y < 3; y++)
            {
                for (uint x = 0; x < 4; x++)
                {
                    int offset = checked((int)((((layer * rows) + y) * pitch) + (x * 4)));
                    Require(actual.AsSpan(offset, 4).SequenceEqual(pixel), "Graph texture readback lost texels from a layer write.");
                }
            }
        }
    }

    private static async Task CheckTexturesAsync(IGraphicDevice device)
    {
        TextureCopyLayout layout = device.GetTextureCopyLayout(TextureFormat.Rgba8Unorm);
        uint pitch = Math.Max(layout.BytesPerRowAlignment, 16);
        var graph = new Graph();
        GraphicsTemplateTexture color = graph.CreateTexture(new() { Width = 4, Height = 3, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.RenderAttachment | TextureUsage.CopySource }, "color");
        GraphicsTemplateTexture copied = graph.CreateTexture(new() { Width = 4, Height = 3, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination | TextureUsage.CopySource }, "copied");
        GraphicsTemplateTexture unused = graph.CreateTexture(new() { Width = 4, Height = 3, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopyDestination }, "unused");
        GraphicsTemplateBuffer<byte> result = graph.CreateBuffer<byte>(new() { Count = pitch * 3, Usage = BufferUsage.CopyDestination, Memory = MemoryPreference.Readback }, "readback");
        graph.AddPass("clear", context =>
        {
            IRenderEncoder render = context.Commands.BeginRenderPass(new()
            {
                ColorAttachments = [new() { View = context.CreateTextureView(color), LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store, ClearValue = new(1, 0, 0, 1) }],
            });
            render.End();
        }).UseTexture(color, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite));
        graph.AddPass("dead", _ => throw new InvalidOperationException("Culled pass was executed."))
            .UseTexture(unused, TextureState.CopyDestination, _copyWrite);
        graph.AddPass("copy", context => context.Commands.CopyTexture(
            new() { Texture = context.GetTexture(color), Width = 4, Height = 3 },
            new() { Texture = context.GetTexture(copied), Width = 4, Height = 3 }))
            .UseTexture(color, TextureState.CopySource, _copyRead).UseTexture(copied, TextureState.CopyDestination, _copyWrite);
        graph.AddPass("readback", context => context.Commands.CopyTextureToBuffer(
            new() { Texture = context.GetTexture(copied), Width = 4, Height = 3 },
            new() { Buffer = context.GetBuffer(result).SliceElements(0, pitch * 3), BytesPerRow = pitch, RowsPerImage = 3 }))
            .UseTexture(copied, TextureState.CopySource, _copyRead).UseBuffer(result, _copyWrite);
        graph.ExportBuffer(result, _hostRead);
        var cpu = new GraphicsShape<int>([]);
        var inputContract = new GraphicsStageContract<int, int>(cpu, cpu, [], [], GraphicsStageEffects.None, inputProjection: _ => 0);
        using GraphicsPipelineTemplate<int, RenderGraphOutput> template = graph.Compile(new GraphicsInputStage<int, int>(inputContract));
        using var execution = new GraphicsPipelineBuilder(device, "texture-readback");
        GraphicsPipelineTemplateInstance instance = execution.Invoke(template, 0);
        using CompiledGraphicsPipeline plan = execution.Compile();
        Require(plan.CulledPassNames.SequenceEqual(["dead"]), "Unused graph branch was not culled.");
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        plan.Record(commands);
        commands.Finish();
        using IGraphicsSubmission submission = device.Queue.Submit([commands]);
        await submission.WaitAsync();
        IGraphicsBuffer<byte> readback = plan.GetBuffer(instance.Buffer(result));
        await readback.MapAsync();
        byte[] actual = new byte[checked((int)readback.Count)];
        readback.CopyTo(actual);
        readback.Unmap();
        byte[] pixel = [255, 0, 0, 255];
        for (uint y = 0; y < 3; y++)
        {
            for (uint x = 0; x < 4; x++)
            {
                Require(actual.AsSpan(checked((int)((y * pitch) + (x * 4))), 4).SequenceEqual(pixel), "Graph texture readback changed the texels.");
            }
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
