using Lumyte.Graphics.ImageEffects;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks the pure drawing dependency boundary and delayed effect callback ownership.</summary>
public sealed partial class CanvasSeparationTests
{
    private sealed record OwnedEffect(TrackedResource Resource) : ImageEffectDefinition
    {
        /// <inheritdoc/>
        public override int InputCount => 1;

        /// <inheritdoc/>
        public override EffectPixelRect GetOutputBounds(ReadOnlySpan<EffectPixelRect> inputs) => inputs[0];

        /// <inheritdoc/>
        public override EffectPixelRect GetRequiredInputBounds(int inputIndex, EffectPixelRect output) => output;

        /// <inheritdoc/>
        public override EffectTemplateImage DeclarePasses(EffectTemplateContext context, Lumyte.Graphics.Pipelines.GraphicsPipelineTemplateBuilder graph, ReadOnlySpan<EffectTemplateImage> inputs)
        {
            context.Prepare(graph, owner => owner.Own(Resource));
            return inputs[0];
        }
    }

    private sealed class TrackedResource : IDisposable
    {
        internal int Disposals { get; private set; }

        public void Dispose() => Disposals++;
    }
}
