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
        GraphicsTemplateTexture output = graph.CreateTexture(descriptor, "image-effect-output");
        SamplerDesc samplerDesc = new() { MinFilter = FilterMode.Nearest, MagFilter = FilterMode.Nearest, MipmapFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge, LodMaxClamp = 0 };
        GraphicsTemplatePass pass = graph.AddPass(
            "image-effect",
            preparation =>
            {
                var resources = new EffectPreparationContext(preparation.Device, owner.ColorSemantic, preparation.Parameter(owner.Shaders));
                preparation.Own(resources);
                ImageEffectShaders shaders = resources.Shaders ?? ImageEffectShaders.Embedded;
                IGraphicsShader vertex = shaders.FullscreenShader ?? resources.Add(preparation.Device.CreateShader(shaders.Fullscreen));
                IGraphicsShader fragment = shaders.EffectsShader ?? resources.Add(preparation.Device.CreateShader(shaders.Effects));
                IGraphicsPipeline pipeline = shaders.Pipeline ?? resources.Add(preparation.Device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment, Label = "image-effect" }));
                return new Payload(resources, pipeline);
            },
            (invocation, payload) =>
        {
            GraphicsPipelineContext context = invocation.Context;
            GraphicsPipelineTexture inputTexture = invocation.Texture(input.Texture);
            GraphicsPipelineTexture backdropTexture = invocation.Texture(backdrop.Texture);
            GraphicsPipelineTexture outputTexture = invocation.Texture(output);
            ValidateAllocation(context.GetTexture(inputTexture), input.Bounds);
            ValidateAllocation(context.GetTexture(backdropTexture), backdrop.Bounds);
            using GraphicsPipelineRenderEncoder render = context.BeginRenderPass(new()
            {
                ColorAttachments = [new() { Texture = outputTexture, LoadOp = AttachmentLoadOp.Clear, StoreOp = AttachmentStoreOp.Store }],
            });
            render.SetPipeline(payload.Pipeline);
            render.SetRenderState(new() { ColorTargets = [new()], Rasterization = new() { Cull = CullMode.None } });
            render.SetViewport(new(0, 0, descriptor.Width, descriptor.Height, 0, 1));
            render.SetScissor(new(0, 0, descriptor.Width, descriptor.Height));
            render.SetBlendConstant(new(0, 0, 0, 0));
            render.SetStencilReference(0);
            var arguments = new EffectArguments(
                context.GetGpuRef(inputTexture),
                context.GetGpuRef(backdropTexture),
                context.GetGpuRef(samplerDesc),
                RelativeBounds(input.Bounds.Offset(offsetX, offsetY), outputBounds),
                RelativeBounds(backdrop.Bounds, outputBounds),
                new Vector4(0, 0, outputBounds.Width, outputBounds.Height),
                settings,
                matrix is null ? extra : Row(matrix, 0),
                Row(matrix, 1),
                Row(matrix, 2),
                Row(matrix, 3),
                Constants(matrix));
            render.SetArguments(in arguments);
            render.Draw(3);
            render.End();
        }).UseTexture(input.Texture, TextureState.Sampled, _sample);
        if (backdrop.Texture != input.Texture)
        {
            pass.UseTexture(backdrop.Texture, TextureState.Sampled, _sample);
        }

        pass.UseTexture(output, TextureState.ColorAttachment, _write);
        pass.UseSampler(samplerDesc);
        return new(output, outputBounds, outputSemantic ?? input.ColorSemantic);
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

    private sealed class Payload(EffectPreparationContext resources, IGraphicsPipeline pipeline) : IDisposable
    {
        internal IGraphicsPipeline Pipeline { get; } = pipeline;

        public void Dispose() => resources.Dispose();
    }
}
