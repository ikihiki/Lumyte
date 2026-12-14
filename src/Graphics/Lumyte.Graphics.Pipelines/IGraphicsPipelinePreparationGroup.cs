namespace Lumyte.Graphics.Pipelines;

/// <summary>Exposes retained members for one shared neutral execution run.</summary>
internal interface IGraphicsPipelinePreparationGroup
{
    /// <summary>Gets the immutable-for-execution member sequence.</summary>
    IReadOnlyList<IGraphicsPipelineLifetime> Members { get; }
}
