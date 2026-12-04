namespace Lumyte.Graphics.Pipelines;

/// <summary>Separates fresh native preparation from fixed shader-reference-dependent upload packing.</summary>
internal interface IGraphicsPipelinePhasedPreparation : IGraphicsPipelineAsyncPreparation
{
    /// <summary>Prepares payload transfers after registration materialization and before any drawing.</summary>
    /// <param name="context">The allocation-only compiled context.</param>
    /// <param name="cancellationToken">Cancellation for started preparation bodies.</param>
    /// <returns>Completion after all started reference-dependent work drains.</returns>
    ValueTask PrepareReferencesAsync(GraphicsPipelinePreparationContext context, CancellationToken cancellationToken);
}
