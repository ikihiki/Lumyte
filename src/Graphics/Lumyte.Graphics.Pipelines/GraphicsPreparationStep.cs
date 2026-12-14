namespace Lumyte.Graphics.Pipelines;

internal sealed record GraphicsPreparationStep(string Name, Func<GraphicsPipelinePreparationContext, bool, CancellationToken, ValueTask> Run);
