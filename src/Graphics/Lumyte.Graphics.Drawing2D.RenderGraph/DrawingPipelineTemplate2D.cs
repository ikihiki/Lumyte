using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Lowers detached builtin drawing streams to ordinary reusable graphics declarations.</summary>
/// <remarks>Layer/effect callbacks are not accepted by this pure DrawList path; use the explicit legacy adapter for those callbacks.</remarks>
public sealed partial class DrawingPipelineTemplate2D : IDisposable
{
    private DrawingPipelineTemplate2D(GraphicsPipelineTemplate template, GraphicsTemplateTexture target, GraphicsTemplateTexture[] textures, GraphicsTemplateParameter<DrawingPipelineResources2D> resources, GraphicsTemplateParameter<ImageEffectShaders?>? effectShaders = null)
    {
        EffectShaders = effectShaders;
        Template = template;
        Target = target;
        Textures = Array.AsReadOnly(textures);
        Resources = resources;
    }

    /// <summary>Gets the canonical immutable graphics definition, inserted with GraphicsPipelineBuilder.Invoke.</summary>
    public GraphicsPipelineTemplate Template { get; }

    /// <summary>Gets the explicitly bound destination symbol.</summary>
    public GraphicsTemplateTexture Target { get; }

    /// <summary>Gets sampled resource symbols in first-use order for explicit per-invocation binding.</summary>
    public IReadOnlyList<GraphicsTemplateTexture> Textures { get; }

    /// <summary>Gets the native shader owner parameter required independently on every invocation.</summary>
    public GraphicsTemplateParameter<DrawingPipelineResources2D> Resources { get; }

    /// <summary>Gets the explicit effect-shader parameter for layered definitions, or null for pure drawing.</summary>
    public GraphicsTemplateParameter<ImageEffectShaders?>? EffectShaders { get; }

    /// <summary>Declares builtin drawing with fixed topology before final graphics culling.</summary>
    /// <param name="list">The source drawing recording, borrowed only during compilation.</param>
    /// <param name="target">The fixed target geometry and attachment contract.</param>
    /// <param name="capabilities">The immutable device capability schema.</param>
    /// <param name="cancellationToken">Cancels compilation before native preparation.</param>
    /// <param name="inputDiscovered">Visits borrowed source views in slot order during compilation only; never retained.</param>
    /// <returns>A graphics-specific reusable definition containing no native owner or frame handles.</returns>
    public static DrawingPipelineTemplate2D Compile(DrawList2D list, DrawingTargetInfo2D target, DeviceCaps capabilities, CancellationToken cancellationToken = default, Action<int, IGraphicsTextureView>? inputDiscovered = null)
    {
        DrawingRecordCompilation2D analysis = DrawingRecordCompiler2D.Compile(list, target, capabilities, cancellationToken, inputDiscovered);
        var builder = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateTexture destination = builder.InputTexture(analysis.Target.Description, "drawing2d.target");
        GraphicsTemplateTexture[] textures = analysis.Textures.Select((schema, index) => builder.InputTexture(schema.Texture, $"drawing2d.image-{index}")).ToArray();
        GraphicsTemplateParameter<DrawingPipelineResources2D> resources = builder.Parameter<DrawingPipelineResources2D>();
        DeclareCore(builder, analysis, destination, textures, resources);

        builder.MarkOutput(destination);
        return new(builder.Compile(), destination, textures, resources);
    }

    /// <summary>Compiles a drawing recording directly into a caller-owned symbolic definition.</summary>
    /// <param name="builder">The shared graphics-specific template author.</param>
    /// <param name="list">The source recording, borrowed only during this declaration.</param>
    /// <param name="geometry">The fixed target geometry and attachment contract.</param>
    /// <param name="target">The target symbol in that definition.</param>
    /// <param name="sampled">The exact ordered sampled symbols matching source first-use order.</param>
    /// <param name="resources">The explicit native-resource parameter, never a captured owner.</param>
    /// <param name="capabilities">The immutable device capability schema.</param>
    /// <param name="cancellationToken">Cancels compilation before native preparation.</param>
    /// <param name="inputDiscovered">Visits borrowed source views in slot order during compilation only; never retained.</param>
    public static void Declare(GraphicsPipelineTemplateBuilder builder, DrawList2D list, DrawingTargetInfo2D geometry, GraphicsTemplateTexture target, IReadOnlyList<GraphicsTemplateTexture> sampled, GraphicsTemplateParameter<DrawingPipelineResources2D> resources, DeviceCaps capabilities, CancellationToken cancellationToken = default, Action<int, IGraphicsTextureView>? inputDiscovered = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Check(target);
        builder.CheckParameter(resources);
        DrawingRecordCompilation2D compilation = DrawingRecordCompiler2D.Compile(list, geometry, capabilities, cancellationToken, inputDiscovered);
        DeclareCore(builder, compilation, target, sampled, resources);
    }

    /// <summary>Closes new admissions without invalidating previously admitted instances.</summary>
    public void Dispose() => Template.Dispose();

    private static void DeclareCore(GraphicsPipelineTemplateBuilder builder, DrawingRecordCompilation2D analysis, GraphicsTemplateTexture target, IReadOnlyList<GraphicsTemplateTexture> sampled, GraphicsTemplateParameter<DrawingPipelineResources2D> resources)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(analysis);
        ArgumentNullException.ThrowIfNull(sampled);
        builder.Check(target);
        builder.CheckParameter(resources);
        if (target.Description != analysis.Target.Description || sampled.Count != analysis.Textures.Count)
        {
            throw new ArgumentException("Drawing target or sampled schema differs from analysis.", nameof(sampled));
        }

        for (int index = 0; index < sampled.Count; index++)
        {
            builder.Check(sampled[index]);
            if (sampled[index].Description != analysis.Textures[index].Texture)
            {
                throw new ArgumentException("Sampled texture descriptor differs from analysis.", nameof(sampled));
            }
        }

        GraphicsTemplateTexture[] textures = sampled.ToArray();
        if (analysis.Target.LoadOp != AttachmentLoadOp.Load)
        {
            builder.AddPass("drawing2d.initialize-target", context =>
            {
                LRgba<double> color = analysis.Target.ClearColor.ToLinear<double>().PremultiplyLinear<double>();
                using GraphicsPipelineRenderEncoder encoder = context.Context.BeginRenderPass(new() { ColorAttachments = [new() { Texture = context.Texture(target), LoadOp = analysis.Target.LoadOp, StoreOp = AttachmentStoreOp.Store, ClearValue = new(color.R, color.G, color.B, color.A) }] });
            }).UseTexture(target, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorWrite), discard: true);
        }

        foreach (DrawingPageAnalysis2D page in analysis.Pages)
        {
            AddPage(builder, analysis, page, target, textures, resources);
        }
    }

    private static void AddPage(GraphicsPipelineTemplateBuilder builder, DrawingRecordCompilation2D analysis, DrawingPageAnalysis2D page, GraphicsTemplateTexture target, GraphicsTemplateTexture[] textures, GraphicsTemplateParameter<DrawingPipelineResources2D> resources)
    {
        int mode = page.IsSimple ? 4 : DrawRecordResources2D.SelectPipelineMode((page.Masks.Length > 0 ? 1 : 0) | (page.Images.Length > 0 ? 2 : 0), page.PaintClosureBound);
        string variant = mode switch { 0 => "-basic", 1 => "-mask", 2 => "-image", 4 => "-solid", 6 => "-image-small", 7 => "-image-medium", _ => string.Empty };
        var artifact = ShaderArtifact.LoadEmbedded(typeof(Renderer2D).Assembly, "Lumyte.Drawing2D.draw-records" + variant + "-fragment.lshader");
        var records = new DrawingTemplateStream2D<DrawRecord2D>(builder, artifact, (ulong)page.Records.Length, "drawing2d.records", _ => page.Records);
        DrawingTemplateStream2D<DrawDirectoryEntry2D>? paints = mode == 4 ? null : new DrawingTemplateStream2D<DrawDirectoryEntry2D>(builder, artifact, (ulong)page.Paints.Length, "drawing2d.paints", _ => page.Paints);
        DrawingTemplateStream2D<DrawDirectoryEntry2D>? clips = mode == 4 || page.Clips.Length == 1 ? null : new DrawingTemplateStream2D<DrawDirectoryEntry2D>(builder, artifact, (ulong)page.Clips.Length, "drawing2d.clips", _ => page.Clips);
        var numeric = new DrawingTemplateRawStream2D<Vector4>(builder, page.Numeric.Length == 0 ? [Vector4.Zero] : page.Numeric, "drawing2d.numeric");
        var nearest = new SamplerDesc { MinFilter = FilterMode.Nearest, MagFilter = FilterMode.Nearest, MipmapFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge, LodMaxClamp = 0 };
        DrawingTemplateStream2D<ImagePaintData2D>? images = page.Images.Length == 0 ? null : new DrawingTemplateStream2D<ImagePaintData2D>(builder, artifact, (ulong)page.Images.Length, "drawing2d.images", context =>
        {
            var values = (ImagePaintData2D[])page.Images.Clone();
            foreach (DrawingPageReference2D reference in page.References.Where(reference => reference.Image))
            {
                values[reference.Descriptor] = values[reference.Descriptor] with { Texture = context.GetGpuRef(textures[reference.Texture], analysis.Textures[reference.Texture].View), Sampler = context.GetGpuRef(reference.Sampler < 0 ? nearest : analysis.Samplers[reference.Sampler]) };
            }

            return values;
        });
        DrawingTemplateStream2D<MaskDescriptor2D>? masks = page.Masks.Length == 0 ? null : new DrawingTemplateStream2D<MaskDescriptor2D>(builder, artifact, (ulong)page.Masks.Length, "drawing2d.masks", context =>
        {
            var values = (MaskDescriptor2D[])page.Masks.Clone();
            foreach (DrawingPageReference2D reference in page.References.Where(reference => !reference.Image))
            {
                values[reference.Descriptor] = values[reference.Descriptor] with { Texture = context.GetGpuRef(textures[reference.Texture], analysis.Textures[reference.Texture].View), Sampler = context.GetGpuRef(reference.Sampler < 0 ? nearest : analysis.Samplers[reference.Sampler]) };
            }

            return values;
        });
        IGpuRef<DrawDirectoryEntry2D> Paint(GraphicsTemplatePreparationContext context) => context.GetGpuRef(paints!.Data);
        IGpuRef<DrawDirectoryEntry2D> Clip(GraphicsTemplatePreparationContext context) => context.GetGpuRef((clips ?? paints)!.Data);
        DrawingTemplateStream2D<DrawBasicMetadata2D>? basic = mode != 0 ? null : new DrawingTemplateStream2D<DrawBasicMetadata2D>(builder, artifact, 1, "drawing2d.metadata", context => [new(Paint(context), Clip(context), context.GetGpuRef(numeric.Data))]);
        DrawingTemplateStream2D<DrawMaskMetadata2D>? masked = mode != 1 ? null : new DrawingTemplateStream2D<DrawMaskMetadata2D>(builder, artifact, 1, "drawing2d.metadata", context => [new(Paint(context), Clip(context), context.GetGpuRef(numeric.Data), context.GetGpuRef(masks!.Data))]);
        DrawingTemplateStream2D<DrawImageMetadata2D>? imaged = mode is not (2 or 6 or 7) ? null : new DrawingTemplateStream2D<DrawImageMetadata2D>(builder, artifact, 1, "drawing2d.metadata", context => [new(Paint(context), Clip(context), context.GetGpuRef(numeric.Data), context.GetGpuRef(images!.Data))]);
        DrawingTemplateStream2D<DrawPageMetadata2D>? full = mode is 0 or 1 or 2 or 4 or 6 or 7 ? null : new DrawingTemplateStream2D<DrawPageMetadata2D>(builder, artifact, 1, "drawing2d.metadata", context => [new(Paint(context), Clip(context), context.GetGpuRef(numeric.Data), context.GetGpuRef(masks!.Data), context.GetGpuRef(images!.Data))]);
        GraphicsTemplatePass? draw = null;
        var nativeComponents = new GraphicsPreparationPipelineBuilder<DrawingPipelineResources2D>();
        GraphicsPreparationValue<PageOwner> retained = nativeComponents.Stage("drawing2d.retain-native", nativeComponents.Input, (context, input) => new PageOwner(input.Retain(context.Device), input, context.Device.Caps.ShaderTarget));
        GraphicsPreparationValue<PageOwner> native = nativeComponents.Stage("drawing2d.native-pipeline", retained, (_, input) =>
        {
            input.Pipeline = input.Resources.Pipeline(mode);
            return input;
        });
        var components = new GraphicsPreparationPipelineBuilder<DrawingPipelineResources2D>();
        GraphicsPreparationValue<PageOwner> value = components.SubPipeline("drawing2d.native-resources", components.Input, nativeComponents.Compile(native));
        GraphicsPreparationValue<PageOwner> Pack<T>(string name, DrawingTemplateStream2D<T>? stream, GraphicsPreparationValue<PageOwner> input)
            where T : struct, IShaderArguments
        {
            return stream is null ? input : components.StageAsync(name, input, async (context, owner, token) =>
            {
                await stream.PackAsync(context, context.ForPass(draw!), token).ConfigureAwait(false);
                return owner;
            });
        }

        value = Pack("drawing2d.geometry-records", records, value);
        value = Pack("drawing2d.paint-directory", paints, value);
        value = Pack("drawing2d.clip-directory", clips, value);
        value = Pack("drawing2d.image-payloads", images, value);
        value = Pack("drawing2d.mask-payloads", masks, value);
        value = Pack("drawing2d.basic-metadata", basic, value);
        value = Pack("drawing2d.mask-metadata", masked, value);
        value = Pack("drawing2d.image-metadata", imaged, value);
        value = Pack("drawing2d.full-metadata", full, value);
        GraphicsPreparationValue<PageOwner> packed = components.StageAsync("drawing2d.numeric-payload", value, async (context, owner, token) =>
        {
            await numeric.PackAsync(context, token).ConfigureAwait(false);
            return owner;
        });
        GraphicsTemplatePass initialize = builder.AddPass("drawing2d.pack", components.Compile(packed), resources, (_, _) => { }).PrepareAfterShaderReferences();
        GraphicsTemplatePass transfer = builder.AddPass("drawing2d.upload", context =>
        {
            records.Copy(context);
            paints?.Copy(context);
            clips?.Copy(context);
            images?.Copy(context);
            masks?.Copy(context);
            basic?.Copy(context);
            masked?.Copy(context);
            imaged?.Copy(context);
            full?.Copy(context);
            numeric.Copy(context);
        });

        // Drawing is a distinct sync pass. Its payload is borrowed from this invocation's pack stage.
        draw = builder.AddPass("drawing2d.draw", context =>
        {
            PageOwner input = context.GetPayload<PageOwner>(initialize);
            using GraphicsPipelineRenderEncoder encoder = context.Context.BeginRenderPass(new() { ColorAttachments = [new() { Texture = context.Texture(target), LoadOp = AttachmentLoadOp.Load, StoreOp = AttachmentStoreOp.Store }] });
            encoder.SetPipeline(input.Pipeline!);
            encoder.SetRenderState(new() { Rasterization = new() { Cull = CullMode.None }, ColorTargets = [new() { BlendEnable = true, Color = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha }, Alpha = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha } }] });
            encoder.SetViewport(new(0, 0, analysis.Target.Description.Width, analysis.Target.Description.Height, 0, 1));
            encoder.SetScissor(new(0, 0, analysis.Target.Description.Width, analysis.Target.Description.Height));
            encoder.SetBlendConstant(default);
            encoder.SetStencilReference(0);
            uint count = (uint)page.Records.Length;
            IGpuRef<DrawRecord2D> recordRef = context.Context.GetGpuRef(context.ShaderDataBuffer(records.Data));
            Vector2 size = new(analysis.Target.Description.Width, analysis.Target.Description.Height);
            if (mode == 4)
            {
                var args = new SimpleDrawRangeArguments2D(recordRef, context.Context.GetGpuRef(context.Buffer(numeric.Data)), 0, count, size, analysis.Target.PixelOrigin, 0, 0);
                DrawSimple(encoder, args, count, input.Target);
            }
            else if (basic is not null)
            {
                Draw(encoder, new DrawRangeArguments2D<DrawBasicMetadata2D>(recordRef, context.Context.GetGpuRef(context.ShaderDataBuffer(basic.Data)), 0, count, size, analysis.Target.PixelOrigin, 0, 0), count, input.Target);
            }
            else if (masked is not null)
            {
                Draw(encoder, new DrawRangeArguments2D<DrawMaskMetadata2D>(recordRef, context.Context.GetGpuRef(context.ShaderDataBuffer(masked.Data)), 0, count, size, analysis.Target.PixelOrigin, 0, 0), count, input.Target);
            }
            else if (imaged is not null)
            {
                Draw(encoder, new DrawRangeArguments2D<DrawImageMetadata2D>(recordRef, context.Context.GetGpuRef(context.ShaderDataBuffer(imaged.Data)), 0, count, size, analysis.Target.PixelOrigin, 0, 0), count, input.Target);
            }
            else
            {
                Draw(encoder, new DrawRangeArguments2D<DrawPageMetadata2D>(recordRef, context.Context.GetGpuRef(context.ShaderDataBuffer(full!.Data)), 0, count, size, analysis.Target.PixelOrigin, 0, 0), count, input.Target);
            }
        });
        records.Declare(initialize, transfer, draw);
        paints?.Declare(initialize, transfer, draw);
        clips?.Declare(initialize, transfer, draw);
        images?.Declare(initialize, transfer, draw);
        masks?.Declare(initialize, transfer, draw);
        basic?.Declare(initialize, transfer, draw);
        masked?.Declare(initialize, transfer, draw);
        imaged?.Declare(initialize, transfer, draw);
        full?.Declare(initialize, transfer, draw);
        numeric.Declare(initialize, transfer, draw);
        draw.UseTexture(target, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite));
        foreach (int index in page.References.Select(reference => reference.Texture).Where(index => index >= 0).Distinct())
        {
            draw.UseTextureView(textures[index], analysis.Textures[index].View, new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead));
        }

        foreach (SamplerDesc sampler in page.References.Select(reference => reference.Sampler < 0 ? nearest : analysis.Samplers[reference.Sampler]).Distinct())
        {
            draw.UseSampler(sampler);
        }
    }

    private static void Draw<T>(GraphicsPipelineRenderEncoder encoder, DrawRangeArguments2D<T> arguments, uint count, ShaderTarget target)
        where T : struct, IShaderArguments
    {
        if (target == ShaderTarget.SpirV)
        {
            encoder.SetArguments(in arguments);
            encoder.Draw(6, count);
            return;
        }

        for (uint index = 0; index < count; index++)
        {
            DrawRangeArguments2D<T> selected = arguments with { FirstRecord = index, RecordCount = 1 };
            encoder.SetArguments(in selected);
            encoder.Draw(6);
        }
    }

    private static void DrawSimple(GraphicsPipelineRenderEncoder encoder, SimpleDrawRangeArguments2D arguments, uint count, ShaderTarget target)
    {
        if (target == ShaderTarget.SpirV)
        {
            encoder.SetArguments(in arguments);
            encoder.Draw(6, count);
            return;
        }

        for (uint index = 0; index < count; index++)
        {
            SimpleDrawRangeArguments2D selected = arguments with { FirstRecord = index, RecordCount = 1 };
            encoder.SetArguments(in selected);
            encoder.Draw(6);
        }
    }

    private sealed class PageOwner(IDisposable lease, DrawingPipelineResources2D resources, ShaderTarget target) : IDisposable
    {
        internal IGraphicsPipeline? Pipeline { get; set; }

        internal DrawingPipelineResources2D Resources { get; } = resources;

        internal ShaderTarget Target { get; } = target;

        public void Dispose() => lease.Dispose();
    }
}
