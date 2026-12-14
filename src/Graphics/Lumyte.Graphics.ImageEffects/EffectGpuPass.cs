using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using PipelineBuilder = Lumyte.Graphics.Pipelines.GraphicsPipelineTemplateBuilder;

namespace Lumyte.Graphics.ImageEffects;

internal static class EffectGpuPass
{
    private static readonly BarrierScope _sample = new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead);
    private static readonly BarrierScope _write = new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite);

    internal static EffectTemplateImage Declare(EffectTemplateContext owner, PipelineBuilder graph, EffectTemplateImage input, EffectTemplateImage backdrop, EffectPixelRect outputBounds, Vector4 settings, ColorMatrix4x5? matrix = null, int offsetX = 0, int offsetY = 0, Vector4 extra = default, EffectColorSemantic? outputSemantic = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(graph);
        if (input.ColorSemantic != backdrop.ColorSemantic)
        {
            throw new ArgumentException("Effect inputs must have the same color semantic.", nameof(backdrop));
        }

        var descriptor = new TextureDesc
        {
            Width = checked((uint)outputBounds.Width),
            Height = checked((uint)outputBounds.Height),
            Format = TextureFormat.Rgba16Float,
            Usage = TextureUsage.Sampled | TextureUsage.RenderAttachment | TextureUsage.CopySource,
        };
        var targetDescriptor = GraphicsResourceDescriptor.Texture(descriptor);
        var sourceField = new GraphicsResourceField<EffectStageData, IGraphicsTexture>("source", (GraphicsResourceDescriptor<IGraphicsTexture>)input.Field!.Descriptor, data => data.Images[0]);
        var backdropField = new GraphicsResourceField<EffectStageData, IGraphicsTexture>("backdrop", (GraphicsResourceDescriptor<IGraphicsTexture>)backdrop.Field!.Descriptor, data => data.Images[1]);
        var targetField = new GraphicsResourceField<EffectStageData, IGraphicsTexture>("target", targetDescriptor, data => data.Images[2]);
        var shape = new GraphicsShape<EffectStageData>([sourceField, backdropField, targetField]);
        GraphicsResourceOrigin[] origins =
        [
            new(sourceField, GraphicsResourceSource.Logical(input.Value.Resource(input.Field))),
            new(backdropField, GraphicsResourceSource.Logical(backdrop.Value.Resource(backdrop.Field))),
            new(targetField, GraphicsResourceSource.Allocation(targetDescriptor)),
        ];
        var prepareContract = new GraphicsStageContract<EffectStageData, EffectStageData>(owner.Input.Shape, shape, origins, [], GraphicsStageEffects.None);
        GraphicsValue<EffectStageData> prepared = graph.Stage("effect-resources", owner.Input, new GraphicsCpuStage<EffectStageData, EffectStageData>(prepareContract, (context, data) =>
        {
            var resources = new EffectPreparationContext(data.Device, owner.ColorSemantic, data.Shaders);
            context.Own(resources);
            ImageEffectShaders shaders = resources.Shaders ?? ImageEffectShaders.Embedded;
            IGraphicsShader vertex = shaders.FullscreenShader ?? context.AcquireNative(NativeKey(context.HasSession, "effect-vertex/v1", shaders.Fullscreen), 0, () => data.Device.CreateShader(shaders.Fullscreen), resources.Own);
            IGraphicsShader fragment = shaders.EffectsShader ?? context.AcquireNative(NativeKey(context.HasSession, "effect-fragment/v1", shaders.Effects), 0, () => data.Device.CreateShader(shaders.Effects), resources.Own);
            IGraphicsPipeline pipeline = shaders.Pipeline ?? context.AcquireNative(NativeKey(context.HasSession, "effect-pipeline/v1", vertex, fragment), 0, () => data.Device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment, Label = "image-effect" }), resources.Own);
            var payload = new Payload(resources, pipeline);
            context.Own(payload);
            return new(data.Device, data.Shaders, [context.Output(sourceField), context.Output(backdropField), context.Output(targetField)], payload);
        }));
        SamplerDesc samplerDesc = new() { MinFilter = FilterMode.Nearest, MagFilter = FilterMode.Nearest, MipmapFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge, LodMaxClamp = 0 };
        TextureViewDesc sampledView = new() { MipLevelCount = 1, ArrayLayerCount = 1 };
        GraphicsReferenceRequirement[] references = [GraphicsReferenceRequirement.Texture(sourceField, sampledView), GraphicsReferenceRequirement.Texture(backdropField, sampledView), GraphicsReferenceRequirement.Sampler(samplerDesc)];
        GraphicsResourceOrigin[] inherited = [new(sourceField, GraphicsResourceSource.Field(sourceField)), new(backdropField, GraphicsResourceSource.Field(backdropField)), new(targetField, GraphicsResourceSource.Field(targetField))];
        GraphicsResourceAccess[] samples = [new(sourceField, GraphicsAccessKind.Read, TextureState.Sampled, _sample, GraphicsResourceRange.Whole), new(backdropField, GraphicsAccessKind.Read, TextureState.Sampled, _sample, GraphicsResourceRange.Whole)];
        var packingContract = new GraphicsStageContract<EffectStageData, EffectStageData>(shape, shape, inherited, samples, GraphicsStageEffects.None, references: references);
        GraphicsValue<EffectStageData> packed = graph.Stage("effect-arguments", prepared, new GraphicsCpuStage<EffectStageData, EffectStageData>(packingContract, (context, data) =>
        {
            var payload = (Payload)data.State!;
            payload.Arguments = new EffectArguments(
                context.TextureReference(data.Images[0], sampledView),
                context.TextureReference(data.Images[1], sampledView),
                context.SamplerReference(samplerDesc),
                RelativeBounds(input.Bounds.Offset(offsetX, offsetY), outputBounds),
                RelativeBounds(backdrop.Bounds, outputBounds),
                new Vector4(0, 0, outputBounds.Width, outputBounds.Height),
                settings,
                matrix is null ? extra : Row(matrix, 0),
                Row(matrix, 1),
                Row(matrix, 2),
                Row(matrix, 3),
                Constants(matrix));
            return data;
        }));
        var recordingContract = new GraphicsStageContract<EffectStageData, EffectStageData>(shape, shape, inherited, [.. samples, new(targetField, GraphicsAccessKind.Write, TextureState.ColorAttachment, _write, new(sampledView), discard: true)], GraphicsStageEffects.None, references: references);
        GraphicsValue<EffectStageData> result = graph.Stage("image-effect", packed, new GraphicsRecordingStage<EffectStageData, EffectStageData>(recordingContract, (context, data) =>
        {
            var payload = (Payload)data.State!;
            using GraphicsPipelineRenderEncoder render = context.BeginRenderPass(new()
            {
                ColorAttachments = [new() { Texture = data.Images[2], ViewDesc = sampledView, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }],
            });
            render.SetPipeline(payload.Pipeline);
            render.SetRenderState(new() { ColorTargets = [new()], Rasterization = new() { Cull = CullMode.None } });
            render.SetViewport(new(0, 0, descriptor.Width, descriptor.Height, 0, 1));
            render.SetScissor(new(0, 0, descriptor.Width, descriptor.Height));
            render.SetBlendConstant(new(0, 0, 0, 0));
            render.SetStencilReference(0);
            EffectArguments arguments = payload.Arguments;
            render.SetArguments(in arguments);
            render.Draw(3);
            render.End();
            return data;
        }));
        return EffectTemplateImage.FromStage(result, targetField, outputBounds, outputSemantic ?? input.ColorSemantic);
    }

    // Subtract integer origins before conversion so neighboring pixels remain distinct beyond 2^24.
    private static Vector4 RelativeBounds(EffectPixelRect bounds, EffectPixelRect origin) => new((long)bounds.X - origin.X, (long)bounds.Y - origin.Y, bounds.Width, bounds.Height);

    private static Vector4 Row(ColorMatrix4x5? matrix, int row) => matrix is null ? Vector4.Zero : new(matrix.Coefficients[row * 5], matrix.Coefficients[(row * 5) + 1], matrix.Coefficients[(row * 5) + 2], matrix.Coefficients[(row * 5) + 3]);

    private static Vector4 Constants(ColorMatrix4x5? matrix) => matrix is null ? Vector4.Zero : new(matrix.Coefficients[4], matrix.Coefficients[9], matrix.Coefficients[14], matrix.Coefficients[19]);

    private static void ValidateAllocation(IGraphicsTexture texture, EffectPixelRect bounds)
    {
        if (texture.Format != TextureFormat.Rgba16Float || texture.MipLevels != 1 || texture.ArrayLayers != 1 || texture.Width != bounds.Width || texture.Height != bounds.Height || (texture.Usage & TextureUsage.Sampled) == 0)
        {
            throw new ArgumentException("Effect input must be a sampled, single-mip/layer Rgba16Float allocation matching its bounds.", nameof(texture));
        }
    }

    private static SessionSignature NativeKey(bool enabled, string domain, object first, object? second = null)
    {
        if (!enabled)
        {
            return default;
        }

        using var signature = new SessionSignatureBuilder(domain);
        signature.AddReference(first);
        signature.AddReference(second);
        return signature.Finish();
    }

    private sealed class Payload(EffectPreparationContext resources, IGraphicsPipeline pipeline) : IDisposable
    {
        internal IGraphicsPipeline Pipeline { get; } = pipeline;

        internal EffectArguments Arguments { get; set; }

        public void Dispose() => resources.Dispose();
    }
}
