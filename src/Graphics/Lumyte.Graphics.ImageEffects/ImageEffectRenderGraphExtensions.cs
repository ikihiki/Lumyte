using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.RenderGraph;
using RenderGraphBuilder = Lumyte.Graphics.RenderGraph.RenderGraph;

namespace Lumyte.Graphics.ImageEffects;

/// <summary>Adds image-effect passes to RenderGraph, which manages dependencies, barriers and temporary images.</summary>
public static class ImageEffectRenderGraphExtensions
{
    /// <summary>Appends exposure, saturation, vignette and optional Reinhard tone mapping.</summary>
    /// <param name="plan">The graph owning all fixed and temporary resources.</param>
    /// <param name="input">The graph-local premultiplied HDR image.</param>
    /// <param name="exposure">The exposure in stops.</param>
    /// <param name="saturation">The nonnegative saturation multiplier.</param>
    /// <param name="vignette">The vignette strength in [0, 1].</param>
    /// <param name="toneMap">Whether to convert scene-linear values to display-linear values.</param>
    /// <returns>The graph-local output.</returns>
    public static EffectImage AppendPostProcess(this RenderGraphBuilder plan, EffectImage input, float exposure = 0, float saturation = 1, float vignette = 0, bool toneMap = false)
        => plan.AppendEffect(new PostProcessEffect(exposure, saturation, vignette, toneMap), input);

    /// <summary>Appends ColorMatrix passes from parameters and returns the owned output.</summary>
    /// <param name="plan">The caller-owned render graph.</param>
    /// <param name="input">The graph-local input image.</param>
    /// <param name="matrix">The immutable color matrix.</param>
    /// <returns>The graph-local output; fixed resources belong to the graph and its compiled plan.</returns>
    public static EffectImage AppendColorMatrix(this RenderGraphBuilder plan, EffectImage input, ColorMatrix4x5 matrix)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.AppendEffect(new ColorMatrixEffect(matrix), input);
    }

    /// <summary>Appends GaussianBlur passes from parameters and returns the owned output.</summary>
    /// <param name="plan">The caller-owned render graph.</param>
    /// <param name="input">The graph-local input image.</param>
    /// <param name="sigmaX">The finite nonnegative horizontal device-pixel sigma.</param>
    /// <param name="sigmaY">The finite nonnegative vertical device-pixel sigma.</param>
    /// <returns>The graph-local output; fixed resources belong to the graph and its compiled plan.</returns>
    public static EffectImage AppendGaussianBlur(this RenderGraphBuilder plan, EffectImage input, float sigmaX, float sigmaY)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.AppendEffect(new GaussianBlurEffect(sigmaX, sigmaY), input);
    }

    /// <summary>Appends Opacity passes from parameters and returns the owned output.</summary>
    /// <param name="plan">The caller-owned render graph.</param>
    /// <param name="input">The graph-local input image.</param>
    /// <param name="opacity">The finite multiplier in [0, 1].</param>
    /// <returns>The graph-local output; fixed resources belong to the graph and its compiled plan.</returns>
    public static EffectImage AppendOpacity(this RenderGraphBuilder plan, EffectImage input, float opacity)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.AppendEffect(new OpacityEffect(opacity), input);
    }

    /// <summary>Appends Composite passes from parameters and returns the owned output.</summary>
    /// <param name="plan">The caller-owned render graph.</param>
    /// <param name="source">The graph-local source image.</param>
    /// <param name="backdrop">The graph-local backdrop image.</param>
    /// <param name="mode">The composition mode.</param>
    /// <param name="sourceOffsetX">The integer horizontal source translation.</param>
    /// <param name="sourceOffsetY">The integer vertical source translation.</param>
    /// <returns>The graph-local output; fixed resources belong to the graph and its compiled plan.</returns>
    public static EffectImage AppendComposite(this RenderGraphBuilder plan, EffectImage source, EffectImage backdrop, EffectCompositeMode mode, int sourceOffsetX = 0, int sourceOffsetY = 0)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.AppendEffect(new CompositeEffect(mode, sourceOffsetX, sourceOffsetY), source, backdrop);
    }

    /// <summary>Registers image-effect state using supplied shaders or embedded defaults.</summary>
    /// <param name="extensions">The graph extension builder.</param>
    /// <param name="shaders">Optional borrowed shader artifacts or modules.</param>
    /// <returns>The same builder.</returns>
    public static RenderGraphExtensionsBuilder AddImageEffects(this RenderGraphExtensionsBuilder extensions, ImageEffectShaders? shaders = null)
        => extensions.Add(graph => new ImageEffectsGraphContext(graph, shaders));

    /// <summary>Appends the effect graph using the graph's shared image-effects extension.</summary>
    /// <param name="plan">The caller-owned render graph.</param>
    /// <param name="graph">The immutable effect graph.</param>
    /// <param name="source">The source image bound to the same render graph.</param>
    /// <returns>The graph-local output; the graph owns preparation and cleanup.</returns>
    /// <remarks>Discard and dispose the graph if preparation fails.</remarks>
    public static EffectImage AppendEffects(this RenderGraphBuilder plan, ImageEffectGraph graph, EffectImage source)
        => GetContext(plan).AppendEffects(graph, source);

    /// <summary>Appends an effect graph into a context whose ownership was established before preparation.</summary>
    /// <param name="plan">The graph receiving passes.</param>
    /// <param name="graph">The immutable effect graph.</param>
    /// <param name="source">The graph-local input image.</param>
    /// <param name="context">The caller-owned context, using the same device and color semantic.</param>
    /// <returns>The graph-local result; the context owns its fixed resources even if preparation fails.</returns>
    /// <remarks>Discard the graph after failure and dispose the context, retrying cleanup if necessary.</remarks>
    public static EffectImage AppendEffectsWithContext(this RenderGraphBuilder plan, ImageEffectGraph graph, EffectImage source, EffectPreparationContext context)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ValidateImage(source);
        ValidateContext(plan, context, source.ColorSemantic);
        try
        {
            return graph.Compile().Append(plan, context, [source]);
        }
        catch
        {
            context.Close();
            throw;
        }
    }

    /// <summary>Appends a reusable analyzed effect pipeline to the caller-owned graph.</summary>
    /// <param name="plan">The graph owning preparation and cleanup.</param>
    /// <param name="pipeline">The immutable CPU definition.</param>
    /// <param name="inputs">Ordered graph-local images.</param>
    /// <returns>The output declared in the same graph.</returns>
    public static EffectImage AppendEffectPipeline(this RenderGraphBuilder plan, ImageEffectPipeline pipeline, params EffectImage[] inputs)
        => GetContext(plan).AppendPipeline(pipeline, inputs);

    /// <summary>Appends using a context already owned by the caller.</summary>
    /// <remarks>Discard the graph and dispose the context after preparation failure.</remarks>
    /// <param name="plan">The destination graph.</param>
    /// <param name="pipeline">The immutable CPU definition.</param>
    /// <param name="context">The preowned matching preparation context.</param>
    /// <param name="inputs">Ordered graph-local images.</param>
    /// <returns>The graph-local output.</returns>
    public static EffectImage AppendEffectPipelineWithContext(this RenderGraphBuilder plan, ImageEffectPipeline pipeline, EffectPreparationContext context, params EffectImage[] inputs)
    {
        ArgumentNullException.ThrowIfNull(pipeline);
        ArgumentNullException.ThrowIfNull(inputs);
        return pipeline.Append(plan, context, inputs);
    }

    /// <summary>Appends one existing effect through the graph's shared image-effects extension.</summary>
    /// <param name="plan">The caller-owned render graph; discard it if append fails.</param>
    /// <param name="effect">The immutable effect with its fixed implementation.</param>
    /// <param name="inputs">Ordered graph-local input images.</param>
    /// <returns>The graph-local output, with fixed resources owned by the graph and its plan.</returns>
    public static EffectImage AppendEffect(this RenderGraphBuilder plan, ImageEffectDefinition effect, params EffectImage[] inputs)
        => GetContext(plan).AppendEffect(effect, inputs);

    /// <summary>Appends one effect into an already owned preparation context.</summary>
    /// <param name="plan">The graph receiving passes.</param>
    /// <param name="effect">The immutable effect definition.</param>
    /// <param name="context">The caller-owned context with matching device and color semantic.</param>
    /// <param name="inputs">The ordered graph-local inputs.</param>
    /// <returns>The graph-local result, with fixed resources owned by the context.</returns>
    /// <remarks>Failure leaves cleanup with the caller; discard the graph and dispose the context.</remarks>
    public static EffectImage AppendEffectWithContext(this RenderGraphBuilder plan, ImageEffectDefinition effect, EffectPreparationContext context, params EffectImage[] inputs)
    {
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(inputs);
        return ImageEffectPipeline.Create(effect).Append(plan, context, inputs);
    }

    internal static void ValidateImage(EffectImage image)
    {
        ArgumentNullException.ThrowIfNull(image.Texture);
        if (image.Bounds.IsEmpty)
        {
            throw new ArgumentException("Effect images must have positive dimensions.", nameof(image));
        }

        if (!Enum.IsDefined(image.ColorSemantic))
        {
            throw new ArgumentException("Unknown effect color semantic.", nameof(image));
        }
    }

    internal static void ValidateContext(RenderGraphBuilder plan, EffectPreparationContext context, EffectColorSemantic semantic)
    {
        _ = RequireDevice(plan);
        ArgumentNullException.ThrowIfNull(context);
        if (!plan.IsBuilding)
        {
            throw new InvalidOperationException("The render graph no longer accepts effect preparation.");
        }

        context.EnsureAlive();
        if (!ReferenceEquals(context.Device, plan.Device) || context.ColorSemantic != semantic)
        {
            throw new ArgumentException("The preparation context must use the graph's device and the inputs' color semantic.", nameof(context));
        }
    }

    private static ImageEffectsGraphContext GetContext(RenderGraphBuilder plan)
    {
        _ = RequireDevice(plan);
        return plan.GetOrAddExtension(static graph => new ImageEffectsGraphContext(graph));
    }

    private static IGraphicDevice RequireDevice(RenderGraphBuilder plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.Device ?? throw new InvalidOperationException("Image-effect passes require a RenderGraph with a graphics device.");
    }
}
