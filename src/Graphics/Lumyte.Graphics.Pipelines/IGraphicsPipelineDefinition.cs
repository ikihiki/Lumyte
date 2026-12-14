namespace Lumyte.Graphics.Pipelines;

/// <summary>Declares a fresh invocation from borrowed input without recording or submitting commands.</summary>
/// <typeparam name="TInput">The borrowed invocation input.</typeparam>
public interface IGraphicsPipelineDefinition<in TInput>
{
    /// <summary>Adds declarations; the builder is borrowed only for this call.</summary>
    /// <param name="pipeline">The receiving invocation builder.</param>
    /// <param name="input">The current input.</param>
    /// <param name="cancellationToken">Cancels declaration.</param>
    void AppendTo(GraphicsPipelineBuilder pipeline, TInput input, CancellationToken cancellationToken = default);
}
