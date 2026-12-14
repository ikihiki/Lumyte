namespace Lumyte.Graphics.Pipelines;

/// <summary>Describes a live ordering edge.</summary>
/// <param name="Before">The preceding execution index.</param>
/// <param name="After">The subsequent execution index.</param>
public sealed record GraphicsPipelineDependencyInfo(int Before, int After);
