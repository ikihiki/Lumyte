namespace Lumyte.Graphics.Pipelines;

/// <summary>Associates an output field with its resource origin.</summary>
/// <param name="Output">The output schema field.</param>
/// <param name="Source">The exact resource origin.</param>
public sealed record GraphicsResourceOrigin(GraphicsResourceField Output, GraphicsResourceSource Source);
