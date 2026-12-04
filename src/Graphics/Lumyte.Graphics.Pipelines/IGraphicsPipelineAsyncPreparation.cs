namespace Lumyte.Graphics.Pipelines;

/// <summary>Prepares fixed live declarations asynchronously without recording or changing topology.</summary>
public interface IGraphicsPipelineAsyncPreparation : IGraphicsPipelinePreparation
{
    /// <summary>Gets a value indicating whether synchronous recording must be rejected before consuming the plan.</summary>
    bool RequiresAsyncPreparation { get; }

    /// <summary>Prepares fresh instance resources before the first command is recorded.</summary>
    /// <param name="context">The borrowed allocation-only context.</param>
    /// <param name="cancellationToken">Cancellation for preparation, never for submitted GPU work.</param>
    /// <returns>The bounded preparation operation.</returns>
    ValueTask PrepareAsync(GraphicsPipelinePreparationContext context, CancellationToken cancellationToken);
}
