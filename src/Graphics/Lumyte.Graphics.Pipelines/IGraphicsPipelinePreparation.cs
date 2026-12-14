namespace Lumyte.Graphics.Pipelines;

/// <summary>Prepares owner-local bindings after live resources exist and before any graph commands are recorded.</summary>
public interface IGraphicsPipelinePreparation : IGraphicsPipelineLifetime
{
    /// <summary>Resolves declared live resources synchronously; never submits, waits, or records GPU commands.</summary>
    /// <param name="context">The allocation-only context valid for this preparation call.</param>
    void Prepare(GraphicsPipelinePreparationContext context);
}
