using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.ImageEffects;

/// <summary>Owns a graphics-specific effect definition specialized at the host-ready metadata phase.</summary>
/// <remarks>Specialization captures exact bounds and semantics, not input handles or native shader owners.</remarks>
public sealed class ImageEffectGraphicsTemplate : IDisposable
{
    private readonly EffectTemplateImage[] _inputs;
    private readonly EffectTemplateImage _output;
    private readonly GraphicsTemplateParameter<ImageEffectShaders?> _shaders;

    internal ImageEffectGraphicsTemplate(GraphicsPipelineTemplate template, EffectTemplateImage[] inputs, EffectTemplateImage output, GraphicsTemplateParameter<ImageEffectShaders?> shaders)
    {
        Template = template;
        _inputs = inputs;
        _output = output;
        _shaders = shaders;
    }

    /// <summary>Gets the canonical GPU recipe template used by normal common Invoke.</summary>
    public GraphicsPipelineTemplate Template { get; }

    /// <summary>Inserts fresh execution identities with explicitly bound images and shader providers.</summary>
    /// <param name="builder">The final common plan builder.</param>
    /// <param name="inputs">Inputs matching the specialized bounds and interpretation.</param>
    /// <param name="shaders">The borrowed per-invocation shader provider.</param>
    /// <returns>The insertion-local result image.</returns>
    public EffectImage Invoke(GraphicsPipelineBuilder builder, ReadOnlySpan<EffectImage> inputs, ImageEffectShaders? shaders = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (inputs.Length != _inputs.Length)
        {
            throw new ArgumentException("Input count does not match specialization.", nameof(inputs));
        }

        var bindings = new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture>();
        for (int index = 0; index < inputs.Length; index++)
        {
            ImageEffectPipelineExtensions.ValidateImage(inputs[index]);
            if (inputs[index].Bounds != _inputs[index].Bounds || inputs[index].ColorSemantic != _inputs[index].ColorSemantic)
            {
                throw new ArgumentException("Image metadata differs from this specialization; specialize the reusable effect topology again.", nameof(inputs));
            }

            bindings.Add(_inputs[index].Texture, inputs[index].Texture);
        }

        GraphicsPipelineTemplateInstance instance = builder.Invoke(Template, bindings, new GraphicsTemplateArguments().Set(_shaders, shaders));
        return new(instance.Texture(_output.Texture), _output.Bounds, _output.ColorSemantic);
    }

    /// <summary>Closes new admissions without invalidating already inserted consumers.</summary>
    public void Dispose() => Template.Dispose();
}
