using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Declares drawing and image effects in one receiving graph without native intermediate images.</summary>
public static class DrawingPipelineExtensions
{
    /// <summary>Draws into a transparent, graph-owned Rgba16Float image at pixel origin zero and scale one.</summary>
    /// <param name="builder">The renderer's session-associated receiving graph.</param>
    /// <param name="renderer">The selected drawing policy and retained resource owner.</param>
    /// <param name="commands">Commands snapshotted during admission.</param>
    /// <param name="imageDescription">A positive, single-mip/layer Rgba16Float descriptor with RenderAttachment and Sampled usage.</param>
    /// <param name="resources">Borrowed drawing services kept alive through renderer retirement.</param>
    /// <param name="effectShaders">Optional borrowed layered-effect shaders.</param>
    /// <param name="cancellationToken">Cancels declaration and recording preparation.</param>
    /// <returns>A same-graph, display-linear premultiplied image for ordinary effect extensions.</returns>
    public static EffectImage AppendDrawing(this GraphicsPipelineBuilder builder, DrawingRenderer2D renderer, DrawList2D commands, TextureDesc imageDescription, DrawingPipelineResources2D resources, ImageEffectShaders? effectShaders = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ValidateDestination(builder, renderer, imageDescription, resources, cancellationToken);
        return renderer.InScope(builder, () =>
        {
            GraphicsPipelineTexture texture = builder.CreateTexture(imageDescription, "drawing2d.image");
            var target = new DrawingTarget2D { Description = imageDescription, Image = new(texture), LoadOp = AttachmentLoadOp.Clear };
            renderer.AppendTo(builder, commands, target, resources, effectShaders, cancellationToken: cancellationToken);
            return new EffectImage(texture, new(0, 0, checked((int)imageDescription.Width), checked((int)imageDescription.Height)), EffectColorSemantic.DisplayLinear);
        });
    }

    /// <summary>Draws a layered recording into a transparent graph-owned image with the same contract as the flat overload.</summary>
    /// <param name="builder">The receiving session-associated graph.</param>
    /// <param name="renderer">The selected drawing policy.</param>
    /// <param name="commands">The layered commands borrowed during admission.</param>
    /// <param name="imageDescription">The sampled Rgba16Float attachment descriptor.</param>
    /// <param name="resources">The borrowed drawing services.</param>
    /// <param name="effectShaders">Optional borrowed effect shaders.</param>
    /// <param name="cancellationToken">Cancels declaration and preparation.</param>
    /// <returns>The graph-local premultiplied display-linear image.</returns>
    public static EffectImage AppendDrawing(this GraphicsPipelineBuilder builder, DrawingRenderer2D renderer, RenderGraphDrawList2D commands, TextureDesc imageDescription, DrawingPipelineResources2D resources, ImageEffectShaders? effectShaders = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ValidateDestination(builder, renderer, imageDescription, resources, cancellationToken);
        return renderer.InScope(builder, () =>
        {
            GraphicsPipelineTexture texture = builder.CreateTexture(imageDescription, "drawing2d.image");
            var target = new DrawingTarget2D { Description = imageDescription, Image = new(texture), LoadOp = AttachmentLoadOp.Clear };
            renderer.AppendTo(builder, commands, target, resources, effectShaders, cancellationToken: cancellationToken);
            return new EffectImage(texture, new(0, 0, checked((int)imageDescription.Width), checked((int)imageDescription.Height)), EffectColorSemantic.DisplayLinear);
        });
    }

    /// <summary>Draws a full logical image source-over at its device-pixel bounds into an external destination, without scaling or color conversion.</summary>
    /// <param name="builder">The same graph that owns input.</param>
    /// <param name="renderer">The selected policy; selection observes one DrawEffectImageCommand2D.</param>
    /// <param name="input">A sampled single-mip/layer Rgba16Float display-linear premultiplied image.</param>
    /// <param name="target">The external Rgba16Float attachment and its pre-recording state; bounds clip to this pixel origin and size.</param>
    /// <param name="resources">The borrowed drawing services.</param>
    /// <param name="effectShaders">Optional borrowed effect shaders.</param>
    /// <param name="cancellationToken">Cancels declaration and preparation.</param>
    /// <returns>The external destination as a same-graph display-linear image; Sampled usage is needed to chain another effect.</returns>
    public static EffectImage AppendDrawing(this GraphicsPipelineBuilder builder, DrawingRenderer2D renderer, EffectImage input, DrawingTarget2D target, DrawingPipelineResources2D resources, ImageEffectShaders? effectShaders = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ValidateDestination(builder, renderer, target.Description, resources, cancellationToken, sampled: false);
        DrawingRecordCompiler2D.ValidateTarget(target);
        ValidateInput(builder, input);
        GraphicsPipelineTexture? linked = target.Image.Linked;
        if (linked is not null)
        {
            builder.CheckResource(linked);
            if (linked.Description != target.Description || ReferenceEquals(linked, input.Texture))
            {
                throw new ArgumentException("The destination must have its declared descriptor and differ from the sampled input.", nameof(target));
            }
        }
        else
        {
            ArgumentNullException.ThrowIfNull(target.Image.Texture);
            TextureDesc actual = new() { Width = target.Image.Texture.Width, Height = target.Image.Texture.Height, MipLevels = target.Image.Texture.MipLevels, ArrayLayers = target.Image.Texture.ArrayLayers, Format = target.Image.Texture.Format, Usage = target.Image.Texture.Usage };
            if (actual != target.Description || ReferenceEquals(input.Texture.Allocation, target.Image.Texture))
            {
                throw new ArgumentException("The destination must match its native descriptor and must not alias the sampled input.", nameof(target));
            }
        }

        renderer.AppendTo(builder, new DrawList2D([new DrawEffectImageCommand2D(input)]), target, resources, effectShaders, cancellationToken: cancellationToken);
        GraphicsPipelineTexture output = linked ?? builder.GetOrImportTexture(target.Image.Texture, target.Image.InitialState, target.Image.InitialScope);
        return new(output, new(checked((int)target.PixelOrigin.X), checked((int)target.PixelOrigin.Y), checked((int)target.Description.Width), checked((int)target.Description.Height)), EffectColorSemantic.DisplayLinear);
    }

    /// <summary>Draws a guarded retained scene into a managed image; acknowledge GPU completion with renderer.CompleteRetained.</summary>
    /// <param name="builder">The retained receiving session graph.</param>
    /// <param name="renderer">A standard renderer bound to this session.</param>
    /// <param name="scene">The read guard kept alive through RecordAsync.</param>
    /// <param name="imageDescription">A sampled Rgba16Float attachment descriptor.</param>
    /// <param name="resources">The borrowed drawing services.</param>
    /// <param name="cancellationToken">Cancels declaration and preparation.</param>
    /// <returns>The graph-local premultiplied display-linear image.</returns>
    public static EffectImage AppendDrawing(this GraphicsPipelineBuilder builder, DrawingRenderer2D renderer, DrawingSceneReadLease2D scene, TextureDesc imageDescription, DrawingPipelineResources2D resources, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ValidateDestination(builder, renderer, imageDescription, resources, cancellationToken);
        renderer.ValidateRetainedAdmission(builder, scene);
        return renderer.InScope(builder, () =>
        {
            GraphicsPipelineTexture texture = builder.CreateTexture(imageDescription, "drawing2d.retained-image");
            var target = new DrawingTarget2D { Description = imageDescription, Image = new(texture), LoadOp = AttachmentLoadOp.Clear };
            renderer.AppendTo(builder, scene, target, resources, cancellationToken);
            return new EffectImage(texture, new(0, 0, checked((int)imageDescription.Width), checked((int)imageDescription.Height)), EffectColorSemantic.DisplayLinear);
        });
    }

    internal static void ValidateInput(GraphicsPipelineBuilder builder, EffectImage input)
    {
        ArgumentNullException.ThrowIfNull(input.Texture);
        builder.CheckResource(input.Texture);
        TextureDesc description = input.Texture.Description;
        if (input.Bounds.IsEmpty || input.ColorSemantic != EffectColorSemantic.DisplayLinear || description.Width != input.Bounds.Width || description.Height != input.Bounds.Height || description.Format != TextureFormat.Rgba16Float || description.MipLevels != 1 || description.ArrayLayers != 1 || (description.Usage & TextureUsage.Sampled) == 0)
        {
            throw new ArgumentException("Drawing requires a same-graph, sampled, display-linear premultiplied Rgba16Float image matching its positive bounds.", nameof(input));
        }
    }

    private static void ValidateDestination(GraphicsPipelineBuilder builder, DrawingRenderer2D renderer, TextureDesc description, DrawingPipelineResources2D resources, CancellationToken token, bool sampled = true)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(renderer);
        ArgumentNullException.ThrowIfNull(description);
        ArgumentNullException.ThrowIfNull(resources);
        renderer.ValidateAdmission(builder);
        token.ThrowIfCancellationRequested();
        resources.ValidateDevice(builder.Device!);
        const TextureUsage Allowed = TextureUsage.RenderAttachment | TextureUsage.Sampled | TextureUsage.CopySource | TextureUsage.CopyDestination;
        if ((description.Usage & ~Allowed) != 0 || description.Width == 0 || description.Height == 0 || description.Width > int.MaxValue || description.Height > int.MaxValue || description.MipLevels != 1 || description.ArrayLayers != 1 || description.Format != TextureFormat.Rgba16Float || (description.Usage & TextureUsage.RenderAttachment) == 0 || (sampled && (description.Usage & TextureUsage.Sampled) == 0))
        {
            throw new ArgumentException("Drawing images require positive single-mip/layer Rgba16Float dimensions and RenderAttachment usage, plus Sampled for managed intermediates.", nameof(description));
        }
    }
}
