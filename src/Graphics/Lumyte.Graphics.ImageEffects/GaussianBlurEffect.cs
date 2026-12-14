using PipelineBuilder = Lumyte.Graphics.Pipelines.GraphicsPipelineTemplateBuilder;

namespace Lumyte.Graphics.ImageEffects;

/// <summary>Defines immutable parameters and region mappings for GaussianBlur.</summary>
public sealed record GaussianBlurEffect : ImageEffectDefinition
{
    /// <summary>Initializes a new instance of the <see cref="GaussianBlurEffect"/> class.</summary>
    /// <param name="sigmaX">The finite nonnegative horizontal device-pixel sigma.</param>
    /// <param name="sigmaY">The finite nonnegative vertical device-pixel sigma.</param>
    public GaussianBlurEffect(float sigmaX, float sigmaY)
    {
        _ = ImageEffectGraph.Radius(sigmaX);
        _ = ImageEffectGraph.Radius(sigmaY);
        SigmaX = sigmaX;
        SigmaY = sigmaY;
    }

    /// <summary>Gets the horizontal device-pixel sigma.</summary>
    public float SigmaX { get; }

    /// <summary>Gets the vertical device-pixel sigma.</summary>
    public float SigmaY { get; }

    /// <inheritdoc/>
    public override int InputCount => 1;

    /// <inheritdoc/>
    public override EffectPixelRect GetOutputBounds(ReadOnlySpan<EffectPixelRect> inputs) => inputs[0].Outset(ImageEffectGraph.Radius(SigmaX), ImageEffectGraph.Radius(SigmaY));

    /// <inheritdoc/>
    public override EffectPixelRect GetRequiredInputBounds(int inputIndex, EffectPixelRect output) => output.Outset(ImageEffectGraph.Radius(SigmaX), ImageEffectGraph.Radius(SigmaY));

    /// <inheritdoc/>
    public override EffectTemplateImage DeclarePasses(EffectTemplateContext context, PipelineBuilder plan, ReadOnlySpan<EffectTemplateImage> inputs)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(plan);
        if (inputs.Length != 1)
        {
            throw new ArgumentException("The effect requires one image.", nameof(inputs));
        }

        EffectTemplateImage input = inputs[0];

        EffectTemplateImage output = input;
        int radiusX = ImageEffectGraph.Radius(SigmaX);
        int radiusY = ImageEffectGraph.Radius(SigmaY);
        if (radiusX > 0)
        {
            output = EffectGpuPass.Declare(context, plan, output, output, output.Bounds.Outset(radiusX, 0), new(1, SigmaX, radiusX, 0));
        }

        if (radiusY > 0)
        {
            output = EffectGpuPass.Declare(context, plan, output, output, output.Bounds.Outset(0, radiusY), new(2, SigmaY, radiusY, 0));
        }

        return output;
    }
}
