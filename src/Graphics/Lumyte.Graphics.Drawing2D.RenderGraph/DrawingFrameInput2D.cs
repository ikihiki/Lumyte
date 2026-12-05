using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Supplies borrowed native images and services for one reusable drawing invocation.</summary>
internal sealed record DrawingFrameInput2D
{
    /// <summary>Initializes a new instance of the <see cref="DrawingFrameInput2D"/> class.</summary>
    /// <param name="target">The destination image and current initial state.</param>
    /// <param name="textures">Images in the schema's fixed first-use order.</param>
    /// <param name="resources">The borrowed drawing shader service.</param>
    /// <param name="effectShaders">The optional borrowed effect shader service.</param>
    public DrawingFrameInput2D(DrawingTextureInput2D target, IReadOnlyList<DrawingTextureInput2D> textures, DrawingPipelineResources2D resources, ImageEffectShaders? effectShaders = null)
    {
        ArgumentNullException.ThrowIfNull(textures);
        ArgumentNullException.ThrowIfNull(resources);
        Target = target;
        Textures = Array.AsReadOnly(textures.ToArray());
        Resources = resources;
        EffectShaders = effectShaders;
    }

    internal DrawingFrameInput2D(GraphicsPipelineTexture target, IReadOnlyList<GraphicsPipelineTexture> textures, DrawingPipelineResources2D resources, ImageEffectShaders? effectShaders = null)
        : this(new DrawingTextureInput2D(target), textures.Select(texture => new DrawingTextureInput2D(texture)).ToArray(), resources, effectShaders)
    {
    }

    /// <summary>Gets the borrowed destination image and its explicit initial state.</summary>
    public DrawingTextureInput2D Target { get; }

    /// <summary>Gets borrowed images in fixed schema order.</summary>
    public IReadOnlyList<DrawingTextureInput2D> Textures { get; }

    /// <summary>Gets the borrowed drawing shader service.</summary>
    public DrawingPipelineResources2D Resources { get; }

    /// <summary>Gets the optional borrowed effect shader service.</summary>
    public ImageEffectShaders? EffectShaders { get; }
}
