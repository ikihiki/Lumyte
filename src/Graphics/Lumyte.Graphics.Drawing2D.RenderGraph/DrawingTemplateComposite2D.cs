using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal static class DrawingTemplateComposite2D
{
    internal static void Declare(GraphicsPipelineTemplateBuilder builder, GraphicsTemplateTexture target, DrawingTargetInfo2D geometry, EffectTemplateImage source, DrawingState2D state, GraphicsTemplateTexture fallback, GraphicsTemplateParameter<DrawingPipelineResources2D> resources, EffectTemplateImage? original = null, bool replace = false)
    {
        var program = new DrawingProgram2D(null, geometry);
        uint root = program.CompileClip(state);
        program.ValidateFiniteData();
        DrawingInstruction[] instructions = program.Instructions.ToArray();
        Vector4[] numeric = program.Data.Count == 0 ? [Vector4.Zero] : program.Data.ToArray();
        ScissorRect scissor = DrawingBounds2D.GetScissor(null, state, geometry, new(source.Bounds.X, source.Bounds.Y, source.Bounds.Width, source.Bounds.Height), original is not null, replace, program.Clip?.Bounds);
        if (scissor.Width == 0 || scissor.Height == 0)
        {
            return;
        }

        var sampler = new SamplerDesc { MinFilter = FilterMode.Nearest, MagFilter = FilterMode.Nearest, MipmapFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge, LodMaxClamp = 0 };
        var stream = new DrawingTemplateStream2D<DrawingInstruction>(builder, DrawingShaders2D.Fragment, (ulong)instructions.Length, "drawing2d.composite.instructions", context =>
        {
            IGpuRef<IGraphicsTextureView> textureRef = context.GetGpuRef(fallback);
            IGpuRef<IGraphicsSampler> samplerRef = context.GetGpuRef(sampler);
            return instructions.Select(instruction => instruction with { Texture = textureRef, Sampler = samplerRef, TextureIndex = -1, SamplerIndex = -1 }).ToArray();
        });
        var data = new DrawingTemplateRawStream2D<Vector4>(builder, numeric, "drawing2d.composite.geometry");
        GraphicsTemplatePass? draw = null;
        var components = new GraphicsPreparationPipelineBuilder<DrawingPipelineResources2D>();
        GraphicsPreparationValue<CompositeOwner> retained = components.Stage("drawing2d.composite.resources", components.Input, (context, input) => new CompositeOwner(input.Retain(context.Device), input));
        GraphicsPreparationValue<CompositeOwner> native = components.Stage("drawing2d.composite.shader", retained, (_, input) =>
        {
            input.Pipeline = input.Resources.RootPipeline;
            return input;
        });
        GraphicsPreparationValue<CompositeOwner> packed = components.StageAsync("drawing2d.composite.instructions", native, async (context, input, token) =>
        {
            await stream.PackAsync(context, context.ForPass(draw!), token).ConfigureAwait(false);
            return input;
        });
        GraphicsPreparationValue<CompositeOwner> uploaded = components.StageAsync("drawing2d.composite.geometry", packed, async (context, input, token) =>
        {
            await data.PackAsync(context, token).ConfigureAwait(false);
            return input;
        });
        GraphicsTemplatePass initialize = builder.AddPass("drawing2d.composite.pack", components.Compile(uploaded), resources, (_, _) => { }).PrepareAfterShaderReferences();
        GraphicsTemplatePass transfer = builder.AddPass("drawing2d.composite.upload", context =>
        {
            stream.Copy(context);
            data.Copy(context);
        });
        draw = builder.AddPass("drawing2d.composite.draw", context =>
        {
            CompositeOwner owner = context.GetPayload<CompositeOwner>(initialize);
            using GraphicsPipelineRenderEncoder encoder = context.Context.BeginRenderPass(new() { ColorAttachments = [new() { Texture = context.Texture(target), LoadOp = AttachmentLoadOp.Load, StoreOp = AttachmentStoreOp.Store }] });
            encoder.SetPipeline(owner.Pipeline!);
            encoder.SetRenderState(new() { Rasterization = new() { Cull = CullMode.None }, ColorTargets = [new() { BlendEnable = !replace && original is null, Color = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha }, Alpha = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha } }] });
            encoder.SetViewport(new(0, 0, geometry.Description.Width, geometry.Description.Height, 0, 1));
            encoder.SetScissor(scissor);
            encoder.SetBlendConstant(default);
            encoder.SetStencilReference(0);
            var arguments = new DrawingArguments(context.Context.GetGpuRef(context.ShaderDataBuffer(stream.Data)), context.Context.GetGpuRef(context.Buffer(data.Data)), (uint)instructions.Length, root, original is null ? 1u : 2u, 1, new(source.Bounds.X, source.Bounds.Y, source.Bounds.Width, source.Bounds.Height), original is { } old ? new(old.Bounds.X, old.Bounds.Y, old.Bounds.Width, old.Bounds.Height) : default, new(geometry.PixelOrigin, 0, 0), context.Context.GetGpuRef(context.Texture(source.Texture)), context.Context.GetGpuRef(context.Texture(original?.Texture ?? fallback)), context.Context.GetGpuRef(sampler));
            encoder.SetArguments(in arguments);
            encoder.Draw(3);
        });
        stream.Declare(initialize, transfer, draw);
        data.Declare(initialize, transfer, draw);
        draw.UseTexture(target, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite));
        foreach (GraphicsTemplateTexture image in new[] { source.Texture, original?.Texture ?? fallback, fallback }.Distinct())
        {
            draw.UseTexture(image, TextureState.Sampled, new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead));
        }

        draw.UseSampler(sampler);
    }

    private sealed class CompositeOwner(IDisposable lease, DrawingPipelineResources2D resources) : IDisposable
    {
        internal DrawingPipelineResources2D Resources { get; } = resources;

        internal IGraphicsPipeline? Pipeline { get; set; }

        public void Dispose() => lease.Dispose();
    }
}
